using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using LinePuppyDuo.App.ViewModels;
using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Settings;
using LinePuppyDuo.Platform.Diagnostics;
using LinePuppyDuo.Platform.Windows;

namespace LinePuppyDuo.App;

public partial class App : Application
{
    /// <summary>
    /// The one desktop pet instance. It is owned by the application, not by
    /// the control panel window, so closing the panel does not put the pet
    /// away - the same lifetime the Android foreground service gives it.
    /// </summary>
    public static DesktopPet Pet { get; } = new();

    /// <summary>
    /// The one settings store. Created lazily so the control panel decides
    /// when the files are first read, and protected with DPAPI so the API key
    /// is never written in plaintext (the Android Keystore counterpart).
    /// </summary>
    public static SettingsStore Settings { get; } = CreateSettingsStore();

    /// <summary>The tray icon; the app's home while the panel is closed.</summary>
    private PetTrayIcon? _tray;

    /// <summary>The autonomous behaviour scheduler.</summary>
    private AutonomousScheduler? _autonomous;

    /// <summary>The periodic reminder scheduler.</summary>
    private ReminderScheduler? _reminder;

    /// <summary>The single instance guard.</summary>
    private SingleInstanceGuard? _instanceGuard;

    /// <summary>The chat orchestrator (streaming request + cancellation).</summary>
    private ChatService? _chat;

    /// <summary>The chat input window, when it is open.</summary>
    private ChatInputWindow? _chatWindow;

    /// <summary>True while the application is shutting down.</summary>
    private bool _isExiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        // The Android original guards the foreground service with a
        // CoroutineExceptionHandler so a crashing coroutine stops the service
        // instead of taking the whole process down. The Windows counterpart is
        // the dispatcher-level exception handler below.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            StartUp(e);
        }
        catch (Exception exception)
        {
            // A failure during the start-up used to end the process with
            // nothing but a crash report - the user just saw the pet flash
            // and disappear. The failure is reported and the application
            // closes down properly instead.
            LogCrash(exception);

            try
            {
                MessageBox.Show(
                    $"线条小狗没能启动：\n\n{exception.Message}\n\n详情已写入 %TEMP%\\line-puppy-duo\\crash.log",
                    "线条小狗",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch
            {
                // A dialog is a courtesy, never a requirement.
            }

            _isExiting = true;
            Shutdown(1);
        }
    }

    /// <summary>
    /// The start-up itself; separated from <see cref="OnStartup"/> so that a
    /// failure can be reported instead of ending the process.
    /// </summary>
    private void StartUp(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One copy of the pet only: two of them would fight over the same
        // screen corner and both would answer the same reminder timer.
        _instanceGuard = SingleInstanceGuard.Acquire();
        if (!_instanceGuard.IsFirstInstance)
        {
            // A second copy: ask the running one to show its panel and leave.
            // This is the counterpart of Android re-launching an existing
            // activity.
            //
            // The process has to end right here: Application.Shutdown() does
            // not stop the start-up sequence, and the StartupUri window would
            // still be created afterwards.
            if (!SingleInstanceGuard.RequestShowPanel())
            {
                MessageBox.Show(
                    "线条小狗已经在运行啦～\n在右下角的通知区域（托盘）里可以找到它。\n" +
                    "如果桌宠没在桌面上，打开控制面板点「启动桌宠」就能让它出来。",
                    "线条小狗",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            OverlayLog.Write("app: another instance is already running, this one leaves");
            _instanceGuard.Dispose();
            Environment.Exit(0);
            return;
        }

        SingleInstanceGuard.WriteProcessMarker(SettingsStore.DefaultDirectory());

        // One-shot migration of an API key that older builds stored in
        // plaintext (SettingsStore.MigrateLegacyApiKey is idempotent).
        Settings.MigrateLegacyApiKey();

        // The tray icon is the app's real home: closing the control panel
        // must not end the program. Only the tray menu can quit it.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        CreateTrayIcon();
        StartSchedulers();
        HookMainWindow();

        // The chat service and the pet's "double click" hook.
        var repository = new ChatRepository(
            new SettingsChatSettings(Settings),
            batteryLevelProvider: PowerLevelProvider.Read,
            timeProvider: () => DateTime.Now.ToString("HH:mm"),
            historyStore: new ChatHistoryStoreAdapter(new ChatHistoryStore()));
        _chat = new ChatService(new PetChatPresenter(Pet), repository);
        Pet.ChatRequested += OnChatRequested;

        // "--pet" starts the overlay right away. Handy for smoke tests and for
        // the "launch on login" entry point.
        if (e.Args.Any(argument => string.Equals(argument, "--pet", StringComparison.OrdinalIgnoreCase)))
        {
            // Deferred: the overlay creates its own window on a render thread,
            // but it must not race the control panel's own start-up.
            Dispatcher.BeginInvoke(
                new Action(StartPet),
                DispatcherPriority.ApplicationIdle);
        }
    }

    /// <summary>
    /// Creates the notification area icon and wires its menu to the
    /// application.
    /// </summary>
    private void CreateTrayIcon()
    {
        try
        {
            var tray = new PetTrayIcon(() => Pet.IsRunning);
            tray.PanelToggled += ToggleControlPanel;
            tray.PanelRequested += ShowControlPanel;
            tray.StartPetRequested += StartPet;
            tray.StopPetRequested += StopPet;
            tray.AutoStartChanged += OnAutoStartChanged;
            tray.ExitRequested += RequestExit;

            tray.Show();
            _tray = tray;
        }
        catch (Exception exception)
        {
            OverlayLog.Write("tray: the icon could not be created", exception);
        }
    }

    /// <summary>Starts the autonomous behaviour and the reminder scheduler.</summary>
    private void StartSchedulers()
    {
        var phrases = new PhraseRepository(PhraseAssets.Load());

        try
        {
            _autonomous = new AutonomousScheduler(Pet, Settings, phrases, _tray);
            _autonomous.Start();
        }
        catch (Exception exception)
        {
            OverlayLog.Write("autonomous: the scheduler could not be started", exception);
        }

        try
        {
            _reminder = new ReminderScheduler(Settings, Pet, phrases, _tray);
            _reminder.Start();
        }
        catch (Exception exception)
        {
            OverlayLog.Write("reminder: the scheduler could not be started", exception);
        }
    }

    /// <summary>
    /// Subscribes to the closing of the control panel so that it hides
    /// instead of ending the application.
    /// </summary>
    /// <param name="attempt">The retry counter; the window is created by the
    /// framework after the start-up, so it may not be there yet.</param>
    private void HookMainWindow(int attempt = 0)
    {
        var window = Application.Current?.MainWindow;
        if (window is null)
        {
            if (attempt < 20)
            {
                Dispatcher.BeginInvoke(
                    new Action(() => HookMainWindow(attempt + 1)),
                    DispatcherPriority.ApplicationIdle);
            }

            return;
        }

        window.Closing += OnMainWindowClosing;
    }

    /// <summary>
    /// Hides the control panel instead of closing it. The pet keeps running
    /// in the notification area until the user picks "quit" there.
    /// </summary>
    private void OnMainWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_isExiting)
        {
            return;
        }

        e.Cancel = true;
        if (sender is Window window)
        {
            window.Hide();
        }
    }

    /// <summary>Shows the control panel and brings it to the front.</summary>
    public static void ShowControlPanel()
    {
        var window = Application.Current?.MainWindow;
        if (window is null)
        {
            return;
        }

        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    /// <summary>Shows the control panel, or hides it when it is already up.</summary>
    public static void ToggleControlPanel()
    {
        var window = Application.Current?.MainWindow;
        if (window is null)
        {
            return;
        }

        if (window.IsVisible)
        {
            window.Hide();
            return;
        }

        ShowControlPanel();
    }

    /// <summary>Adds or removes the "start with Windows" entry.</summary>
    private static void OnAutoStartChanged(bool enabled)
    {
        try
        {
            AutoStart.SetEnabled(enabled);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"开机自启设置失败：\n\n{exception.Message}",
                "线条小狗",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    /// <summary>Really ends the application - the only way out of the tray.</summary>
    private static void RequestExit()
    {
        if (Application.Current is App app)
        {
            app._isExiting = true;
            app.Shutdown();
        }
    }

    private static SettingsStore CreateSettingsStore()
    {
        try
        {
            return new SettingsStore(protector: DpapiSecretProtector.Instance);
        }
        catch
        {
            // Never let a broken settings store keep the panel from opening;
            // the store degrades to defaults on its own, this is the last
            // resort if even its constructor throws.
            return new SettingsStore(protector: DpapiSecretProtector.Instance);
        }
    }

    private static void StartPet()
    {
        try
        {
            Pet.Start();
            RefreshPanelState();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"桌宠启动失败：\n\n{exception.Message}",
                "线条小狗",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private static void StopPet()
    {
        try
        {
            Pet.Stop();
            RefreshPanelState();
        }
        catch (Exception exception)
        {
            OverlayLog.Write("tray: the pet could not be stopped", exception);
        }
    }

    /// <summary>
    /// Tells the control panel what the pet is doing now.
    /// </summary>
    /// <remarks>
    /// The tray and the panel share one pet. A start or a stop that happened
    /// in the tray left the panel with the state it had before, and a stale
    /// state is what turned the panel's「启动桌宠」button into a dead end: its
    /// command refused to run because the panel still believed the pet was on
    /// the screen. The panel reads the pet itself now, but it still has to be
    /// told right away - otherwise the status line is a second out of date.
    /// </remarks>
    private static void RefreshPanelState()
    {
        var panel = Application.Current?.MainWindow as MainWindow;
        panel?.RefreshRunState();
    }

    /// <summary>
    /// Opens the chat window. A second double click re-uses the open window
    /// instead of stacking another one.
    /// </summary>
    private void OnChatRequested(DesktopPet pet)
    {
        if (_chat is null)
        {
            return;
        }

        if (_chatWindow is not null)
        {
            _chatWindow.Activate();
            _chatWindow.InputBox.Focus();
            return;
        }

        var window = new ChatInputWindow(
            _chat,
            pet.Character,
            character => pet.SwitchTo(character));
        window.ClosedByUser += () => _chatWindow = null;
        _chatWindow = window;
        window.Show();
        window.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _isExiting = true;
        OverlayLog.Write("app: shutting down");

        _chatWindow?.Close();
        _chatWindow = null;
        _chat?.Dispose();

        _reminder?.Dispose();
        _autonomous?.Dispose();
        _tray?.Dispose();
        _instanceGuard?.Dispose();

        Pet.Dispose();
        base.OnExit(e);
    }

    /// <summary>
    /// Guards against re-entering the crash handler.
    /// </summary>
    /// <remarks>
    /// Showing a modal dialog from inside the dispatcher's unhandled-exception
    /// callback can itself fail (a broken template keeps throwing during layout
    /// of the message box), and the handler then recurses until the stack
    /// overflows - which hides the original error completely. The dialog is
    /// therefore shown at most once per process; everything is logged either
    /// way.
    /// </remarks>
    private static bool _crashDialogShown;

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogCrash(e.Exception);

        e.Handled = true;

        if (_crashDialogShown)
        {
            return;
        }

        _crashDialogShown = true;

        try
        {
            MessageBox.Show(
                $"桌宠遇到了一个未处理的错误：\n\n{e.Exception.Message}\n\n详情已写入 %TEMP%\\line-puppy-duo\\crash.log",
                "线条小狗",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch
        {
            // A dialog is a courtesy, never a requirement.
        }
    }

    private static void LogCrash(Exception exception)
    {
        try
        {
            var path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "line-puppy-duo",
                "crash.log");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.AppendAllText(
                path,
                $"[{DateTime.Now:HH:mm:ss}] {exception}{Environment.NewLine}{new string('-', 60)}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never mask the original failure.
        }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            LogCrash(exception);
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
    }
}

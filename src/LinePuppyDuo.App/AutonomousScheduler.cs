using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Settings;
using LinePuppyDuo.Platform.Diagnostics;
using LinePuppyDuo.Platform.Windows;

namespace LinePuppyDuo.App;

/// <summary>
/// Picks the pet's own behaviour while the user is away.
/// </summary>
/// <remarks>
/// <para>
/// The Windows counterpart of
/// <c>app/src/main/java/com/linepuppy/app/service/AutonomousBehaviorScheduler.kt</c>.
/// Every eight to fifteen seconds the scheduler wakes up, checks whether the
/// user is idle and, if so, asks the weight table for the next state.
/// </para>
/// <para>
/// The Android original uses "the screen has been on for 45 minutes" as its
/// idle signal. On a desktop the far better signal is the input idle time
/// (<see cref="IdleTime.SinceLastInput"/>): it measures exactly the thing the
/// scheduler cares about - is anybody actually using the machine right now.
/// </para>
/// <para>
/// <b>Threading.</b> The loop runs on a thread pool task. It never touches the
/// animator; the state change goes through <see cref="DesktopPet.Preview"/>,
/// which posts to the render thread on its own.
/// </para>
/// </remarks>
public sealed class AutonomousScheduler : IDisposable
{
    /// <summary>Shortest gap between two checks, in milliseconds.</summary>
    public const int MinIntervalMs = 8_000;

    /// <summary>Longest gap between two checks, in milliseconds.</summary>
    public const int MaxIntervalMs = 15_000;

    /// <summary>The battery level below which the pet complains.</summary>
    public const int LowBatteryThreshold = 20;

    /// <summary>
    /// Minimum gap between two low battery bubbles, in milliseconds - the
    /// <c>LOW_BATTERY_REMINDER_GAP_MS</c> of the Kotlin original.
    /// </summary>
    public const int LowBatteryReminderGapMs = 5 * 60 * 1000;

    /// <summary>Night starts at this hour.</summary>
    public const int NightStartHour = 23;

    /// <summary>Night ends at this hour.</summary>
    public const int NightEndHour = 6;

    /// <summary>How long the user has to stay away before the pet acts.</summary>
    public static readonly TimeSpan IdleThreshold = TimeSpan.FromSeconds(30);

    private readonly DesktopPet _pet;
    private readonly SettingsStore _settings;
    private readonly PhraseRepository _phrases;
    private readonly PetTrayIcon? _tray;
    private readonly Random _random = new();
    private readonly DeviceStateMonitor _deviceMonitor;

    /// <summary>Guards the start/stop transition of the loop.</summary>
    private readonly object _gate = new();

    /// <summary>
    /// The token source of the loop.
    ///
    /// It is replaced by <see cref="Start"/> whenever it was cancelled: a
    /// cancelled source can not be reused, because every
    /// <see cref="Task.Delay(int, CancellationToken)"/> on it raises
    /// <see cref="OperationCanceledException"/> right away.
    /// </summary>
    private CancellationTokenSource _cancellation = new();

    private Task? _loop;
    private long _lastUserInteractionMs;
    private bool _disposed;

    /// <summary>Creates the scheduler.</summary>
    /// <param name="pet">The overlay controller.</param>
    /// <param name="settings">The settings store.</param>
    /// <param name="phrases">The bundled phrase library.</param>
    /// <param name="tray">The tray icon, used for the balloon notifications.</param>
    public AutonomousScheduler(
        DesktopPet pet,
        SettingsStore settings,
        PhraseRepository phrases,
        PetTrayIcon? tray = null)
    {
        _pet = pet ?? throw new ArgumentNullException(nameof(pet));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _phrases = phrases ?? throw new ArgumentNullException(nameof(phrases));
        _tray = tray;

        _lastUserInteractionMs = Environment.TickCount64;
        _deviceMonitor = new DeviceStateMonitor(HandleLowBattery, HandleSedentary);
    }

    /// <summary>Raised when the scheduler picked a new state.</summary>
    public event Action<PuppyState>? StateSelected;

    /// <summary>Starts the loop and the device monitor.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _loop is not null)
            {
                return;
            }

            // A cancelled token source can not be reused: the loop would
            // receive an already cancelled token, the first Task.Delay
            // would raise OperationCanceledException and the loop would end
            // immediately - the scheduler would look alive but would never
            // tick again. Every Start() after a Stop() therefore needs a
            // fresh source.
            if (_cancellation.IsCancellationRequested)
            {
                _cancellation.Dispose();
                _cancellation = new CancellationTokenSource();
            }

            _pet.Notice += OnPetNotice;

            try
            {
                _deviceMonitor.Start();
            }
            catch (Exception exception)
            {
                OverlayLog.Write("autonomous: cannot start the device monitor", exception);
            }

            // The token is captured on purpose: the loop must keep running
            // with the source of its own generation, even when a later
            // Start() replaces the field.
            var token = _cancellation.Token;
            _loop = Task.Run(() => RunAsync(token));
        }
    }

    /// <summary>Stops the loop and the device monitor.</summary>
    public void Stop()
    {
        Task? loop;

        lock (_gate)
        {
            _pet.Notice -= OnPetNotice;

            try
            {
                _cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            // The handle of the loop is cleared so that a later Start() may
            // run a new one; the old task is awaited outside of the lock.
            loop = _loop;
            _loop = null;
        }

        // Wait for the old loop so that a Start() right after the Stop()
        // can not end up with two loops at the same time. The loop never
        // blocks on the UI thread (the pet posts its work to the render
        // thread), so the bounded wait can not deadlock the caller.
        if (loop is not null)
        {
            try
            {
                loop.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
                // The loop faulted; the reason went to the log already.
            }
        }

        try
        {
            _deviceMonitor.Stop();
        }
        catch (Exception exception)
        {
            OverlayLog.Write("autonomous: cannot stop the device monitor", exception);
        }
    }

    /// <summary>
    /// The pure decision function: 70% sleep at night, otherwise a gentle
    /// mix.
    /// </summary>
    /// <param name="hour">The current hour, 0 - 23.</param>
    /// <param name="roll">A random number from 0 to 99.</param>
    /// <returns>The state the pet should play.</returns>
    public static PuppyState ChooseState(int hour, int roll)
    {
        var night = hour >= NightStartHour || hour < NightEndHour;
        if (night)
        {
            if (roll < 70)
            {
                return PuppyState.Sleep;
            }

            if (roll < 90)
            {
                return PuppyState.Idle;
            }

            return PuppyState.Walk;
        }

        if (roll < 40)
        {
            return PuppyState.Idle;
        }

        if (roll < 80)
        {
            return PuppyState.Walk;
        }

        return PuppyState.Sleep;
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var delayMs = _random.Next(MinIntervalMs, MaxIntervalMs + 1);
            try
            {
                await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                // The token source was disposed while the delay was pending
                // (a restart disposes the old source). The loop has to end
                // instead of faulting the task.
                break;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                Tick();
            }
            catch (Exception exception)
            {
                OverlayLog.Write("autonomous: the tick failed", exception);
            }
        }
    }

    /// <summary>
    /// One round of the scheduler: pick a state and let the pet play it.
    /// </summary>
    private void Tick()
    {
        if (!_pet.IsRunning)
        {
            return;
        }

        if (!CanChangeState())
        {
            return;
        }

        var state = ChooseState(DateTime.Now.Hour, _random.Next(100));

        // The Kotlin original stops the pet from walking when the user turned
        // the autonomous walk off.
        if (state == PuppyState.Walk && !_settings.Current.AutonomousWalkEnabled)
        {
            state = PuppyState.Idle;
        }

        _pet.Preview(state);
        StateSelected?.Invoke(state);
    }

    /// <summary>
    /// Decides whether the pet may change its own state right now.
    /// </summary>
    /// <remarks>
    /// The pet keeps its hands off while the user is around, while a chat is
    /// running, while the radial menu is open and while a character switch is
    /// still animating.
    /// </remarks>
    private bool CanChangeState()
    {
        if (_pet.IsBusy || _pet.IsSwitching)
        {
            return false;
        }

        if (_pet.State is PuppyState.Talking or PuppyState.Dizzy)
        {
            return false;
        }

        if (IdleTime.SinceLastInput < IdleThreshold)
        {
            return false;
        }

        if (Environment.TickCount64 - Interlocked.Read(ref _lastUserInteractionMs) <
            (long)IdleThreshold.TotalMilliseconds)
        {
            return false;
        }

        return true;
    }

    private void OnPetNotice(string message)
    {
        // The pet raises this whenever the user touches it; that counts as an
        // interaction just like the keyboard does.
        Interlocked.Exchange(ref _lastUserInteractionMs, Environment.TickCount64);
    }

    // ---- Device state -----------------------------------------------------

    /// <summary>
    /// The low battery bubble. The Kotlin original keeps one bubble per five
    /// minutes, because the device monitor and the autonomous scheduler can
    /// both notice the same battery episode.
    /// </summary>
    private void HandleLowBattery()
    {
        var now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastLowBatteryReminderMs) < LowBatteryReminderGapMs)
        {
            return;
        }

        Interlocked.Exchange(ref _lastLowBatteryReminderMs, now);

        var character = _pet.CurrentCharacter;
        var phrase = _phrases.RandomPhrase(character, PhraseCategory.LowBattery);
        Notify(phrase, "小电提醒");
    }

    private long _lastLowBatteryReminderMs = long.MinValue / 4;

    /// <summary>The "you have been sitting for too long" bubble.</summary>
    private void HandleSedentary()
    {
        var character = _pet.CurrentCharacter;
        var phrase = _phrases.RandomPhrase(character, PhraseCategory.SedentaryReminder);
        Notify(phrase, "休息一下");
    }

    /// <summary>
    /// Shows the phrase in the bubble and as a tray balloon. The pet plays
    /// the wave animation so the user notices.
    /// </summary>
    private void Notify(string text, string title)
    {
        if (_pet.IsRunning)
        {
            _pet.Preview(PuppyState.Wave);
            _pet.Say(text);
        }

        try
        {
            _tray?.ShowBalloon(title, text);
        }
        catch (Exception exception)
        {
            OverlayLog.Write("autonomous: cannot show the balloon", exception);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _deviceMonitor.Dispose();
        _cancellation.Dispose();
    }
}

/// <summary>
/// Watches the battery and the input idle time and reports the two device
/// states the pet cares about.
/// </summary>
/// <remarks>
/// <para>
/// The Windows counterpart of
/// <c>app/src/main/java/com/linepuppy/app/service/DeviceStateMonitor.kt</c>.
/// The Android version listens for battery broadcasts and for the screen
/// being switched on and off; here the battery comes from
/// <see cref="PowerMonitor"/> and the "screen is on" proxy becomes the input
/// idle time.
/// </para>
/// <para>
/// Low battery fires once per "below 20% and unplugged" episode. Sedentary
/// fires once per continuous 45 minute idle period, and then the window is
/// pushed forward so the reminder repeats every 45 minutes while the user
/// stays away.
/// </para>
/// </remarks>
internal sealed class DeviceStateMonitor : IDisposable
{
    /// <summary>The battery level below which the pet complains.</summary>
    public const int LowBatteryThreshold = 20;

    /// <summary>How long the user has to be away before the pet complains.</summary>
    public static readonly TimeSpan SedentaryThreshold = TimeSpan.FromMinutes(45);

    /// <summary>
    /// Below this idle time the user is considered to be present.
    /// </summary>
    public static readonly TimeSpan ActivityThreshold = TimeSpan.FromSeconds(30);

    /// <summary>How often the device state is polled, in milliseconds.</summary>
    public const int TickMs = 30_000;

    private readonly Action _onLowBattery;
    private readonly Action _onSedentary;
    private readonly Dispatcher? _dispatcher;

    /// <summary>Guards the start/stop transition of the polling loop.</summary>
    private readonly object _gate = new();

    private CancellationTokenSource? _cancellation;
    private Task? _loop;

    /// <summary>The start of the current idle window.</summary>
    private DateTimeOffset _idleAnchor = DateTimeOffset.Now;

    /// <summary>True once the idle window was aligned with the last input.</summary>
    private bool _idleWindowAligned;

    /// <summary>
    /// 1 once the low battery bubble was shown for the current episode, 0
    /// otherwise.
    ///
    /// The flag is written by two different threads: the polling loop runs
    /// on the thread pool and the power event arrives through the
    /// dispatcher. It is therefore only touched through
    /// <see cref="Interlocked"/>, which provides the memory barriers a
    /// "volatile" field would provide. It is deliberately not declared
    /// "volatile": a volatile field can not be passed by reference without
    /// raising CS0420, and Interlocked offers the atomic test-and-set that
    /// the plain flag was missing.
    /// </summary>
    private int _lowBatteryNotified;

    private bool _disposed;

    /// <summary>Creates the monitor.</summary>
    /// <param name="onLowBattery">Called when the battery runs low.</param>
    /// <param name="onSedentary">Called when the user sits still for too long.</param>
    /// <param name="dispatcher">The dispatcher used to marshal the callbacks.</param>
    public DeviceStateMonitor(
        Action onLowBattery,
        Action onSedentary,
        Dispatcher? dispatcher = null)
    {
        _onLowBattery = onLowBattery ?? throw new ArgumentNullException(nameof(onLowBattery));
        _onSedentary = onSedentary ?? throw new ArgumentNullException(nameof(onSedentary));
        _dispatcher = dispatcher ?? Application.Current?.Dispatcher;
    }

    /// <summary>Starts listening.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _loop is not null)
            {
                return;
            }

            PowerMonitor.Changed += OnPowerChanged;

            try
            {
                PowerMonitor.Start();
            }
            catch (Exception exception)
            {
                OverlayLog.Write("device monitor: cannot start the power monitor", exception);
            }

            CheckBattery(PowerMonitor.Read());

            // The source of a previous generation is never reused: a
            // cancelled source would end the new loop on its first tick.
            _cancellation?.Dispose();
            _cancellation = new CancellationTokenSource();

            // The token is captured on purpose: the loop must keep running
            // with the source of its own generation, even when a later
            // Stop() clears the field.
            var token = _cancellation.Token;
            _loop = Task.Run(() => RunAsync(token));
        }
    }

    /// <summary>Stops listening.</summary>
    public void Stop()
    {
        CancellationTokenSource? cancellation;
        Task? loop;

        lock (_gate)
        {
            // The teardown belongs inside the lock: Start() subscribes the
            // power event there as well, and a Start() that runs into a
            // Stop() must not leave a dangling subscription behind.
            PowerMonitor.Changed -= OnPowerChanged;

            try
            {
                PowerMonitor.Stop();
            }
            catch (Exception exception)
            {
                OverlayLog.Write("device monitor: cannot stop the power monitor", exception);
            }

            cancellation = _cancellation;

            // The source is dropped as well: a later Start() has to build a
            // new one, and a cancelled source must never be handed out
            // again.
            _cancellation = null;
            loop = _loop;
            _loop = null;
        }

        if (cancellation is not null)
        {
            try
            {
                // Cancel before disposing: the pending delay then ends with
                // an OperationCanceledException, which the loop expects.
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        if (loop is not null)
        {
            try
            {
                // Wait for the loop so that a Start() right after the Stop()
                // can not run two polling loops at the same time. The loop
                // only posts to the dispatcher, so the bounded wait can not
                // deadlock the caller.
                loop.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
                // The loop faulted; the reason went to the log already.
            }
        }

        // The source is released at the very end, when no delay of the loop
        // can be registered on it any more.
        cancellation?.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TickMs, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                // The token source was disposed while the delay was pending.
                // The loop has to end instead of faulting the task.
                break;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                CheckBattery(PowerMonitor.Read());
                CheckSedentary();
            }
            catch (Exception exception)
            {
                OverlayLog.Write("device monitor: the tick failed", exception);
            }
        }
    }

    private void OnPowerChanged(PowerStatus status)
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            CheckBattery(status);
            return;
        }

        dispatcher.BeginInvoke(new Action(() => CheckBattery(status)));
    }

    /// <summary>
    /// The low battery rule: complain once while the battery is below the
    /// threshold and the machine is not charging, and reset as soon as either
    /// of the two changes.
    /// </summary>
    /// <param name="status">The current power state.</param>
    private void CheckBattery(PowerStatus status)
    {
        if (!status.HasBattery)
        {
            // No battery at all: there is nothing to complain about, and the
            // bubble is armed again for the next machine that has one.
            Interlocked.Exchange(ref _lowBatteryNotified, 0);
            return;
        }

        if (status.BatteryPercent < LowBatteryThreshold && !status.OnAcPower)
        {
            // The compare-exchange is the one shot: the power event and the
            // polling loop may hit this rule at the same time, and only the
            // thread that sees the old value shows the bubble. A plain
            // read-then-write would let both of them through and the bubble
            // would be shown twice.
            if (Interlocked.CompareExchange(ref _lowBatteryNotified, 1, 0) != 0)
            {
                return;
            }

            _onLowBattery();
            return;
        }

        // The episode ended (the machine charges again or the battery is
        // full): arm the bubble for the next episode.
        Interlocked.Exchange(ref _lowBatteryNotified, 0);
    }

    /// <summary>
    /// The sedentary rule: complain after 45 minutes without any input and
    /// push the window forward so it repeats while the user stays away.
    /// </summary>
    private void CheckSedentary()
    {
        var now = DateTimeOffset.Now;
        var idle = IdleTime.SinceLastInput;

        if (idle < ActivityThreshold)
        {
            // The user is around: the idle window starts now.
            _idleAnchor = now;
            _idleWindowAligned = false;
            return;
        }

        if (!_idleWindowAligned)
        {
            // The first tick after the user left: align the window with the
            // exact moment of the last input.
            _idleAnchor = now - idle;
            _idleWindowAligned = true;
        }

        if (now - _idleAnchor < SedentaryThreshold)
        {
            return;
        }

        _idleAnchor = now;
        _onSedentary();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _cancellation?.Dispose();
    }
}

/// <summary>
/// Loads the bundled phrase library of the application.
/// </summary>
/// <remarks>
/// The phrases live in an embedded resource of the app assembly; the
/// repository itself stays free of any file system access, exactly like the
/// Kotlin original, where the asset is parsed inside the repository.
/// </remarks>
internal static class PhraseAssets
{
    private const string ResourceName = "LinePuppyDuo.App.Assets.puppy_phrases.json";

    /// <summary>Reads the phrase library.</summary>
    /// <returns>The phrases, keyed by <c>CHARACTER:category</c>.</returns>
    public static IReadOnlyDictionary<string, string[]> Load()
    {
        try
        {
            using var stream = typeof(PhraseAssets).Assembly.GetManifestResourceStream(ResourceName);
            if (stream is null)
            {
                OverlayLog.Write("phrases: the embedded resource is missing");
                return new Dictionary<string, string[]>(StringComparer.Ordinal);
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            return PhraseRepository.ParseAssetJson(reader.ReadToEnd());
        }
        catch (Exception exception)
        {
            OverlayLog.Write("phrases: cannot read the embedded resource", exception);
            return new Dictionary<string, string[]>(StringComparer.Ordinal);
        }
    }
}

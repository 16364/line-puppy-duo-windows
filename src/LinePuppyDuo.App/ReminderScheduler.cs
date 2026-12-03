using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Settings;
using LinePuppyDuo.Platform.Diagnostics;
using LinePuppyDuo.Platform.Windows;

namespace LinePuppyDuo.App;

/// <summary>
/// The periodic "time to stretch" reminder.
/// </summary>
/// <remarks>
/// <para>
/// The Windows counterpart of the v1.5.2 reminder of
/// <c>app/src/main/java/com/linepuppy/app/service/PetOverlayService.kt</c>.
/// Every N minutes the pet says one in-character line in the bubble and
/// raises a tray balloon.
/// </para>
/// <para>
/// <b>Rescheduling.</b> The Kotlin original only reschedules the timer when
/// the reminder configuration really changed - that was the bug v1.5.2 fixed:
/// reading the settings on every tick kept resetting the countdown, so the
/// reminder never fired. The same rule applies here: the countdown is only
/// restarted when <c>ReminderEnabled</c> or <c>ReminderIntervalMinutes</c>
/// change, never because some other setting was touched.
/// </para>
/// <para>
/// <b>Fallback.</b> When no API key is configured - or when the request
/// fails - the reminder falls back to the bundled phrase library, so the
/// feature works out of the box.
/// </para>
/// </remarks>
public sealed class ReminderScheduler : IDisposable
{
    /// <summary>Shortest reminder interval, in minutes.</summary>
    public const int MinMinutes = AppSettings.MinReminderMinutes;

    /// <summary>Longest reminder interval, in minutes.</summary>
    public const int MaxMinutes = AppSettings.MaxReminderMinutes;

    /// <summary>How long a single reminder request may take, in milliseconds.</summary>
    public const int RequestTimeoutMs = 60_000;

    private const string MaltesePrompt =
        "用马尔济斯小狗的口吻，用一句不超过25个汉字的话提醒主人起来活动、喝水或休息。" +
        "只输出这句话，不要动作标签。";

    private const string GoldenPrompt =
        "用小金毛小狗的口吻，用一句不超过25个汉字的话提醒主人起来活动、喝水或休息。" +
        "只输出这句话，不要动作标签。";

    private static readonly Regex ActionTag = new(@"^\[[A-Z]+\]\s*", RegexOptions.Compiled);

    private readonly SettingsStore _settings;
    private readonly DesktopPet _pet;
    private readonly PhraseRepository _phrases;
    private readonly PetTrayIcon? _tray;
    private readonly ChatRepository _chat;
    private readonly object _gate = new();

    private CancellationTokenSource? _timer;
    private bool _lastEnabled;
    private int _lastInterval = -1;
    private bool _started;
    private bool _disposed;

    /// <summary>Creates the scheduler.</summary>
    /// <param name="settings">The settings store.</param>
    /// <param name="pet">The overlay controller.</param>
    /// <param name="phrases">The bundled phrase library.</param>
    /// <param name="tray">The tray icon, used for the balloon notification.</param>
    public ReminderScheduler(
        SettingsStore settings,
        DesktopPet pet,
        PhraseRepository phrases,
        PetTrayIcon? tray = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _pet = pet ?? throw new ArgumentNullException(nameof(pet));
        _phrases = phrases ?? throw new ArgumentNullException(nameof(phrases));
        _tray = tray;

        _chat = new ChatRepository(
            new SettingsChatSettings(settings),
            batteryLevelProvider: () => PowerMonitor.Read().BatteryPercent);
    }

    /// <summary>Raised when a reminder was delivered.</summary>
    public event Action<string>? ReminderDelivered;

    /// <summary>Starts listening for the settings and arms the timer.</summary>
    public void Start()
    {
        if (_disposed)
        {
            return;
        }

        if (_started)
        {
            // A second Start() would subscribe to Settings.Changed a second
            // time. Every settings change would then be applied twice and
            // the reminder would be armed twice, so the pet would nag twice
            // as often.
            return;
        }

        _started = true;
        _settings.Changed += OnSettingsChanged;
        Apply(_settings.Current);
    }

    /// <summary>Stops the timer and stops listening for the settings.</summary>
    public void Stop()
    {
        _settings.Changed -= OnSettingsChanged;
        _started = false;

        // The remembered configuration is dropped as well: otherwise the
        // Apply() of the next Start() would see an unchanged configuration
        // and would not arm the timer again.
        lock (_gate)
        {
            _lastEnabled = false;
            _lastInterval = -1;
        }

        CancelTimer();
    }

    /// <summary>
    /// Applies a settings snapshot. The timer is only restarted when the
    /// reminder configuration really changed.
    /// </summary>
    /// <param name="settings">The snapshot.</param>
    private void OnSettingsChanged(AppSettings settings) => Apply(settings);

    private void Apply(AppSettings settings)
    {
        var enabled = settings.ReminderEnabled;
        var minutes = Math.Clamp(settings.ReminderIntervalMinutes, MinMinutes, MaxMinutes);

        lock (_gate)
        {
            // The bug of the Kotlin original: rescheduling on every settings
            // change reset the countdown over and over, so the reminder never
            // fired. Only a real change of the configuration restarts it.
            if (enabled == _lastEnabled && minutes == _lastInterval)
            {
                return;
            }

            _lastEnabled = enabled;
            _lastInterval = minutes;

            CancelTimer();

            if (!enabled)
            {
                return;
            }

            _timer = new CancellationTokenSource();
            _ = RunAsync(minutes, _timer.Token);
        }
    }

    private void CancelTimer()
    {
        var timer = Interlocked.Exchange(ref _timer, null);
        if (timer is null)
        {
            return;
        }

        try
        {
            timer.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        timer.Dispose();
    }

    private async Task RunAsync(int minutes, CancellationToken cancellationToken)
    {
        var interval = TimeSpan.FromMinutes(minutes);

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await TriggerAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception exception)
            {
                OverlayLog.Write("reminder: the round failed", exception);
            }
        }
    }

    /// <summary>
    /// Delivers one reminder: an AI line when the endpoint is configured, the
    /// bundled phrase otherwise.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    private async Task TriggerAsync(CancellationToken cancellationToken)
    {
        var character = _pet.CurrentCharacter;
        var line = await GenerateLineAsync(character, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(line))
        {
            line = _phrases.RandomPhrase(character, PhraseCategory.SedentaryReminder);
        }

        var text = CleanActionTag(line);
        Deliver(text);
    }

    /// <summary>
    /// Asks the model for one short in-character reminder line.
    /// </summary>
    /// <remarks>
    /// A single shot request that never touches the chat history - the same
    /// <c>streamOnce</c> the Kotlin original uses.
    /// </remarks>
    /// <param name="character">The pet that speaks the line.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>The line, or an empty string when there is none.</returns>
    private async Task<string> GenerateLineAsync(
        PuppyCharacter character,
        CancellationToken cancellationToken)
    {
        try
        {
            var config = _settings.Current.ToApiConfig();
            if (!config.IsConfigured)
            {
                return string.Empty;
            }

            var prompt = character == PuppyCharacter.Maltese ? MaltesePrompt : GoldenPrompt;
            var messages = new[]
            {
                new ChatMessage(ChatRole.System, prompt),
                new ChatMessage(ChatRole.User, "现在说"),
            };

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeoutMs);

            var reply = new StringBuilder();
            await foreach (var chunk in _chat
                .StreamOnceAsync(config, messages, timeout.Token)
                .ConfigureAwait(false))
            {
                reply.Append(chunk);
            }

            return reply.ToString().Trim();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            OverlayLog.Write("reminder: the AI request failed", exception);
            return string.Empty;
        }
    }

    /// <summary>
    /// Strips the action tag the model sometimes prefixes its answer with.
    /// </summary>
    /// <param name="text">The raw answer.</param>
    /// <returns>The clean line.</returns>
    public static string CleanActionTag(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "汪呜！该休息一下啦~";
        }

        var cleaned = ActionTag.Replace(text.Trim(), string.Empty).Trim();
        return cleaned.Length == 0 ? "汪呜！该休息一下啦~" : cleaned;
    }

    /// <summary>Shows the line in the bubble and as a tray balloon.</summary>
    /// <param name="text">The line.</param>
    private void Deliver(string text)
    {
        if (_pet.IsRunning)
        {
            _pet.Preview(PuppyState.Wave);
            _pet.Say(text);
        }

        try
        {
            _tray?.ShowBalloon("线条小狗提醒你", text);
        }
        catch (Exception exception)
        {
            OverlayLog.Write("reminder: cannot show the balloon", exception);
        }

        ReminderDelivered?.Invoke(text);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }

    /// <summary>
    /// Feeds the chat layer with the live settings.
    /// </summary>
    /// <remarks>
    /// The Kotlin original passes the settings flow into the repository; the
    /// port keeps the same idea behind the small
    /// <see cref="IChatSettings"/> interface.
    /// </remarks>
    private sealed class SettingsChatSettings : IChatSettings
    {
        private readonly SettingsStore _store;

        public SettingsChatSettings(SettingsStore store) => _store = store;

        public bool MemoryEnabled => _store.Current.MemoryEnabled;

        public ApiConfig ToApiConfig() => _store.Current.ToApiConfig();
    }
}

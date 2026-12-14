using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Settings;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// The single view model of the control panel.
/// </summary>
/// <remarks>
/// <para>
/// This is the Windows counterpart of <c>ui/MainViewModel.kt</c>: it owns the
/// <see cref="SettingsStore"/> (through <see cref="App.Settings"/>) and the
/// <see cref="DesktopPet"/> (through <see cref="App.Pet"/>), and every tab view
/// model delegates its commands back here. That way there is exactly one
/// place that writes settings and one place that talks to the overlay.
/// </para>
/// <para>
/// <b>Re-entrancy:</b> <see cref="SettingsStore"/> raises
/// <see cref="SettingsStore.Changed"/> synchronously from inside
/// <c>Save</c>/<c>Set*</c>, which the tab view models call from property
/// setters. <see cref="IsApplyingSettings"/> marks the window in which the
/// snapshot is pushed back into the view models, so the sliders and switches
/// do not bounce the value straight back into the store.
/// </para>
/// <para>
/// <b>Size / opacity:</b> pushed straight into
/// <see cref="DesktopPet.SizeScale"/> and <see cref="DesktopPet.Opacity"/>, so
/// the sliders change the running pet immediately; a change made while the pet
/// is stopped is applied when it is started next.
/// </para>
/// </remarks>
public sealed class MainViewModel : ObservableObject
{
    /// <summary>How long a toast stays visible.</summary>
    private static readonly TimeSpan NoticeLifetime = TimeSpan.FromSeconds(6);

    /// <summary>
    /// How long the size and opacity sliders wait before the new value is
    /// written to disk.
    /// </summary>
    /// <remarks>
    /// The sliders push their value into the running pet right away - that is
    /// what makes them feel live. Only the write to disk is delayed: a drag
    /// produces dozens of values, and writing the settings file (plus the
    /// secret file, plus a full refresh of the panel) for every one of them
    /// used to block the UI thread so badly that Windows reported the
    /// application as hung.
    /// </remarks>
    private static readonly TimeSpan AppearanceCommitDelay = TimeSpan.FromMilliseconds(400);

    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _appearanceCommitTimer;

    private AppSettings _settings;
    private PanelTab _selectedTab = PanelTab.Pet;
    private ICommand? _selectedTabCommand;
    private StatusNotice? _notice;
    private bool _isPetRunning;
    private bool _isApplyingSettings;
    private bool _sizeChangePendingRestart;
    private AppSettings? _pendingSettings;
    private int _applyQueued;
    private CharacterArtwork _artwork = CharacterArtwork.None;
    private DispatcherTimer? _noticeTimer;

    /// <summary>The pet size that still has to be written to disk.</summary>
    private float? _pendingPetScale;

    /// <summary>The pet opacity that still has to be written to disk.</summary>
    private float? _pendingPetAlpha;

    /// <summary>Creates the view model.</summary>
    /// <param name="dispatcher">The UI thread dispatcher; <c>null</c> uses the current one.</param>
    /// <param name="settings">The settings store; <c>null</c> uses the application wide one.</param>
    /// <param name="pet">The overlay controller; <c>null</c> uses the application wide one.</param>
    /// <param name="artwork">The decoded portraits; <c>null</c> decodes them.</param>
    public MainViewModel(
        Dispatcher? dispatcher = null,
        SettingsStore? settings = null,
        IPetOverlay? pet = null,
        CharacterArtwork? artwork = null)
    {
        _dispatcher = dispatcher ?? Dispatcher.CurrentDispatcher;
        Settings = settings ?? App.Settings;
        Pet = pet ?? App.Pet;
        _settings = Settings.Current;
        _artwork = artwork ?? CharacterArtworkLoader.Load();

        PetTab = new PetTabViewModel(this);
        ApiTab = new ApiTabViewModel(this);
        AboutTab = new AboutTabViewModel(this);

        _selectedTabCommand = new RelayCommand(SelectTab);

        // The run buttons are never disabled. A button that is greyed out
        // because a flag drifted out of sync is a dead end: the user clicks
        // it, nothing happens, and the pet never comes back. The commands
        // report what the pet was actually doing instead.
        StartPetCommand = new RelayCommand(StartPet);
        StopPetCommand = new RelayCommand(StopPet);
        TogglePetCommand = new RelayCommand(() =>
        {
            if (IsPetRunning)
            {
                StopPet();
            }
            else
            {
                StartPet();
            }
        });
        SwitchCharacterCommand = new RelayCommand(SwitchCharacterNow);
        DismissNoticeCommand = new RelayCommand(DismissNotice);
        Toggle3DArtworkCommand = new RelayCommand(
            () => Change3DArtwork(!_settings.Use3DArtwork));

        BuildCharacterCards();
        ApplySettings(_settings, fromStore: true);
        HookPet();
        IsPetRunning = Pet.IsRunning;
        UpdateStatus();

        _statusTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _statusTimer.Tick += OnStatusTick;
        _statusTimer.Start();

        _appearanceCommitTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = AppearanceCommitDelay,
        };
        _appearanceCommitTimer.Tick += OnAppearanceCommit;

        Settings.Changed += OnSettingsChanged;
    }

    /// <summary>The settings store behind the panel.</summary>
    public SettingsStore Settings { get; }

    /// <summary>The overlay controller behind the panel.</summary>
    public IPetOverlay Pet { get; }

    /// <summary>The newest settings snapshot.</summary>
    public AppSettings CurrentSettings => _settings;

    /// <summary>The character the user picked.</summary>
    public PuppyCharacter CurrentCharacter => _settings.SelectedCharacter;

    /// <summary>The character cards, in fixed order (Maltese first).</summary>
    public ObservableCollection<CharacterCardViewModel> CharacterCards { get; } =
        new ObservableCollection<CharacterCardViewModel>();

    /// <summary>The「桌宠」tab.</summary>
    public PetTabViewModel PetTab { get; }

    /// <summary>The「API 配置」tab.</summary>
    public ApiTabViewModel ApiTab { get; }

    /// <summary>The「关于」tab.</summary>
    public AboutTabViewModel AboutTab { get; }

    /// <summary>Starts the overlay.</summary>
    public ICommand StartPetCommand { get; }

    /// <summary>Stops the overlay.</summary>
    public ICommand StopPetCommand { get; }

    /// <summary>Flips the overlay state.</summary>
    public ICommand TogglePetCommand { get; }

    /// <summary>Switches the character on the desktop.</summary>
    public ICommand SwitchCharacterCommand { get; }

    /// <summary>Clears the toast.</summary>
    public ICommand DismissNoticeCommand { get; }

    /// <summary>Switches between the 3D puppy and the flat cutout artwork.</summary>
    public ICommand Toggle3DArtworkCommand { get; }

    /// <summary>The selected tab.</summary>
    public PanelTab SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (!SetProperty(ref _selectedTab, value))
            {
                return;
            }

            OnPropertyChanged(nameof(SelectedTabIndex));
        }
    }

    /// <summary>The selected tab as an index (for the <c>TabControl</c>).</summary>
    public int SelectedTabIndex
    {
        get => (int)_selectedTab;
        set
        {
            if (value >= 0 && value <= 2)
            {
                SelectedTab = (PanelTab)value;
            }
        }
    }

    /// <summary>The command bound to a tab header button.</summary>
    public ICommand SelectedTabCommand
    {
        get => _selectedTabCommand!;
        set => SetProperty(ref _selectedTabCommand, value);
    }

    /// <summary>Whether the overlay is on the desktop.</summary>
    /// <remarks>
    /// The tab's own flag is pushed on <em>every</em> assignment, not only on
    /// a change of this one. The two flags drifted apart before: the tab kept
    /// saying "the pet is with you" while the pet was gone, and its start
    /// button - whose CanExecute reads that flag - stayed disabled for good.
    /// </remarks>
    public bool IsPetRunning
    {
        get => _isPetRunning;
        private set
        {
            var changed = SetProperty(ref _isPetRunning, value);

            PetTab.IsRunning = value;
            PetTab.RaiseCanExecuteChanged();

            if (changed)
            {
                OnPropertiesChanged(nameof(RunStateText), nameof(StatusText));
            }

            UpdateStatus();
        }
    }

    /// <summary>"桌宠运行中" / "桌宠未启动".</summary>
    public string RunStateText => _isPetRunning ? "桌宠运行中" : "桌宠未启动";

    /// <summary>The full status bar text.</summary>
    public string StatusText { get; private set; } = string.Empty;

    /// <summary>True while <see cref="ApplySettings"/> is pushing values back.</summary>
    public bool IsApplyingSettings => _isApplyingSettings;

    /// <summary>The toast, or <c>null</c>.</summary>
    public StatusNotice? Notice
    {
        get => _notice;
        set
        {
            if (SetProperty(ref _notice, value))
            {
                OnPropertyChanged(nameof(HasNotice));
            }
        }
    }

    /// <summary>True when a toast is visible.</summary>
    public bool HasNotice => _notice is not null;

    /// <summary>
    /// Re-reads the overlay state after something outside the panel started
    /// or stopped it (the <c>--pet</c> command line switch).
    /// </summary>
    public void RefreshFromPet() => SyncPetState();

    /// <summary>
    /// Reads the pet's real state and pushes it into the panel.
    /// </summary>
    /// <remarks>
    /// This is the one place that decides whether the panel believes the pet
    /// is running. It is called on every status tick and after every start or
    /// stop - no matter whether the request came from the panel, from the
    /// tray or from the command line. A start that happened in the tray used
    /// to leave the panel behind with a stale state, and a stale state is
    /// what turned the "启动桌宠" button into a dead end.
    /// </remarks>
    public void SyncPetState()
    {
        IsPetRunning = Pet.IsRunning;
        UpdateStatus();
    }

    /// <summary>Clears the toast.</summary>
    public void DismissNotice() => Notice = null;

    /// <summary>
    /// Selects a tab from a command parameter (index, <see cref="PanelTab"/>
    /// or its name).
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    public void SelectTab(object? parameter)
    {
        switch (parameter)
        {
            case int index:
                SelectedTabIndex = index;
                break;
            case PanelTab tab:
                SelectedTab = tab;
                break;
            case string text when int.TryParse(text, out var parsed):
                SelectedTabIndex = parsed;
                break;
            case string text when Enum.TryParse<PanelTab>(text, ignoreCase: true, out var named):
                // Enum.TryParse also accepts a plain number ("5"), and that
                // would leave the tab control with an index it does not have.
                if (Enum.IsDefined(named))
                {
                    SelectedTab = named;
                }

                break;
        }
    }

    /// <summary>Chooses the character (persisted immediately).</summary>
    /// <param name="character">The character.</param>
    public void SelectCharacter(PuppyCharacter character)
    {
        // The overlay has a character of its own and only adopts the persisted
        // one when it starts, so the two can drift apart. The card that is
        // clicked therefore has to be pushed to the pet even when it is
        // already the persisted character - otherwise clicking that card
        // would do nothing at all.
        var shown = Pet.Character;
        if (character == _settings.SelectedCharacter && shown == character)
        {
            return;
        }

        Settings.SetCharacter(character);

        if (Pet.IsRunning && shown != character)
        {
            Pet.SwitchTo(character);
        }

        Report(NoticeKind.Success, $"已切换到 {PuppyCharacterInfo.Label(character)}。");
    }

    /// <summary>Switches to the other character on the desktop and in the settings.</summary>
    public void SwitchCharacterNow()
    {
        // Toggle away from the character the pet actually shows, not from the
        // persisted one - the two are not always the same.
        var next = PuppyCharacterInfo.Other(
            Pet.IsRunning ? Pet.Character : _settings.SelectedCharacter);
        Settings.SetCharacter(next);
        Pet.SwitchCharacter();
        Report(NoticeKind.Info, $"换伙伴：{PuppyCharacterInfo.Label(next)} 上场。");
    }

    /// <summary>Persists a new pet size and pushes it to the running overlay.</summary>
    /// <param name="scale">0.5 - 1.5.</param>
    public void ChangePetScale(float scale)
    {
        // The pet follows the slider immediately; the write to disk waits for
        // the drag to settle.
        Pet.SizeScale = scale;
        _pendingPetScale = scale;
        _appearanceCommitTimer.Stop();
        _appearanceCommitTimer.Start();
        MarkSizeChange();
    }

    /// <summary>Persists a new pet opacity and pushes it to the running overlay.</summary>
    /// <param name="alpha">0.3 - 1.0.</param>
    public void ChangePetAlpha(float alpha)
    {
        // The pet follows the slider immediately; the write to disk waits for
        // the drag to settle.
        Pet.Opacity = alpha;
        _pendingPetAlpha = alpha;
        _appearanceCommitTimer.Stop();
        _appearanceCommitTimer.Start();
        MarkSizeChange();
    }

    /// <summary>
    /// Writes the pending size and opacity to disk.
    /// </summary>
    private void OnAppearanceCommit(object? sender, EventArgs e)
    {
        _appearanceCommitTimer.Stop();

        var scale = _pendingPetScale;
        _pendingPetScale = null;
        if (scale is not null)
        {
            Settings.SetPetScale(scale.Value);
        }

        var alpha = _pendingPetAlpha;
        _pendingPetAlpha = null;
        if (alpha is not null)
        {
            Settings.SetPetAlpha(alpha.Value);
        }
    }

    /// <summary>Persists the memory switch.</summary>
    /// <param name="enabled">The new value.</param>
    public void ChangeMemoryEnabled(bool enabled) => Settings.SetMemoryEnabled(enabled);

    /// <summary>Persists the reminder switch.</summary>
    /// <param name="enabled">The new value.</param>
    public void ChangeReminderEnabled(bool enabled) => Settings.SetReminderEnabled(enabled);

    /// <summary>Persists the reminder interval.</summary>
    /// <param name="minutes">5 - 240.</param>
    public void ChangeReminderMinutes(int minutes) => Settings.SetReminderInterval(minutes);

    /// <summary>Saves the API editor through the settings store.</summary>
    /// <param name="baseUrl">The endpoint.</param>
    /// <param name="apiKey">The effective plaintext key.</param>
    /// <param name="modelName">The model.</param>
    /// <param name="maltesePrompt">The Maltese prompt.</param>
    /// <param name="goldenPrompt">The golden retriever prompt.</param>
    public void SaveApiSettings(
        string baseUrl,
        string apiKey,
        string modelName,
        string maltesePrompt,
        string goldenPrompt) =>
        Settings.SaveApiSettings(baseUrl, apiKey, modelName, maltesePrompt, goldenPrompt);

    /// <summary>Starts the overlay.</summary>
    public void StartPet()
    {
        try
        {
            var outcome = Pet.Start();

            // The overlay starts with its own defaults; push the persisted
            // appearance right away so the slider values are honoured. The
            // character belongs to it as well: without this the pet would
            // always come up as the Maltese, no matter what is stored.
            Pet.SetCharacter(_settings.SelectedCharacter);
            Pet.SizeScale = _settings.PetScale;
            Pet.Opacity = _settings.PetAlpha;

            SyncPetState();

            if (Pet.IsRunning)
            {
                _sizeChangePendingRestart = false;
            }

            switch (outcome)
            {
                case PetStartOutcome.AlreadyRunning:
                    Report(NoticeKind.Info, "桌宠已经在桌面上啦。");
                    break;

                case PetStartOutcome.Rebuilt:
                    Report(NoticeKind.Success, "桌宠的窗口不见了，已经重新拉起来～");
                    break;

                case PetStartOutcome.Unavailable:
                    Report(NoticeKind.Error, "桌宠已经退出了，从托盘重新启动一次应用就好。");
                    break;

                default:
                    Report(NoticeKind.Success, "桌宠上桌啦，双击它可以聊天。");
                    break;
            }
        }
        catch (Exception exception)
        {
            Report(NoticeKind.Error, $"启动失败：{exception.Message}");
            SyncPetState();
        }
    }

    /// <summary>Stops the overlay.</summary>
    public void StopPet()
    {
        Pet.Stop();
        SyncPetState();
        Report(NoticeKind.Info, "桌宠已收起，设置都还留着。");
    }

    /// <summary>Plays one animation on the overlay.</summary>
    /// <param name="state">The animation.</param>
    /// <returns><see langword="false"/> when the overlay is not running.</returns>
    public bool PreviewState(PuppyState state)
    {
        if (!Pet.IsRunning)
        {
            return false;
        }

        Pet.Preview(state);
        UpdateStatus();
        return true;
    }

    /// <summary>
    /// Switches between the 3D sprite sheets and the flat cutout artwork.
    /// </summary>
    /// <param name="enabled">True for the 3D puppy.</param>
    public void Change3DArtwork(bool enabled)
    {
        Settings.SetUse3DArtwork(enabled);
        Pet.Use3DArtwork = enabled;
        Report(
            NoticeKind.Info,
            enabled ? "桌宠已换成 3D 小狗（Unreal 渲染）。" : "桌宠已换回 2D 原画。");
        UpdateStatus();
    }

    /// <summary>Shows a toast.</summary>
    /// <param name="kind">The severity of the toast.</param>
    /// <param name="text">The message.</param>
    /// <param name="autoHide">Whether the toast disappears by itself.</param>
    public void Report(NoticeKind kind, string text, bool autoHide = true)
    {
        Notice = new StatusNotice(kind, text);
        if (!autoHide)
        {
            return;
        }

        _noticeTimer ??= new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = NoticeLifetime,
        };
        _noticeTimer.Stop();
        _noticeTimer.Tick -= OnNoticeTimeout;
        _noticeTimer.Tick += OnNoticeTimeout;
        _noticeTimer.Start();
    }

    /// <summary>Detaches the view model from the store and the overlay.</summary>
    public void Detach()
    {
        // The sliders may still hold a value that was never written: the
        // window is closing, so it has to be committed now.
        FlushAppearance();

        Settings.Changed -= OnSettingsChanged;
        UnhookPet();
        _statusTimer.Stop();
        _statusTimer.Tick -= OnStatusTick;
        _appearanceCommitTimer.Stop();
        _appearanceCommitTimer.Tick -= OnAppearanceCommit;
        if (_noticeTimer is not null)
        {
            _noticeTimer.Stop();
            _noticeTimer.Tick -= OnNoticeTimeout;
        }
    }

    /// <summary>Writes a pending size or opacity to disk right away.</summary>
    private void FlushAppearance()
    {
        if (!_appearanceCommitTimer.IsEnabled && _pendingPetScale is null && _pendingPetAlpha is null)
        {
            return;
        }

        _appearanceCommitTimer.Stop();
        OnAppearanceCommit(this, EventArgs.Empty);
    }

    /// <summary>
    /// Pushes a snapshot into every tab. Public so a change made elsewhere
    /// (the overlay's own menus, a restored settings file) shows up too.
    /// </summary>
    /// <param name="settings">The snapshot.</param>
    /// <param name="fromStore">True when the snapshot came from the store.</param>
    public void ApplySettings(AppSettings settings, bool fromStore)
    {
        _settings = settings;

        var previousApplying = _isApplyingSettings;
        _isApplyingSettings = true;
        try
        {
            PetTab.ApplySettings(settings);
            ApiTab.ApplySettings(settings);
            Pet.Use3DArtwork = settings.Use3DArtwork;
            UpdateSelection();
        }
        finally
        {
            _isApplyingSettings = previousApplying;
        }

        OnPropertiesChanged(nameof(CurrentSettings), nameof(CurrentCharacter));
        if (fromStore)
        {
            OnPropertyChanged(nameof(StatusText));
        }
    }

    /// <summary>Updates the pet size in the running overlay.</summary>
    /// <param name="scale">0.5 - 1.5.</param>
    public void ApplyPetScale(float scale) => Pet.SizeScale = scale;

    /// <summary>Updates the pet opacity in the running overlay.</summary>
    /// <param name="alpha">0.3 - 1.0.</param>
    public void ApplyPetOpacity(float alpha) => Pet.Opacity = alpha;

    /// <summary>Rebuilds the status text from the live overlay state.</summary>
    public void UpdateStatus()
    {
        var parts = new List<string>
        {
            Pet.IsRunning ? "桌宠运行中" : "桌宠未启动",
            PuppyCharacterInfo.Label(_settings.SelectedCharacter),
        };

        if (Pet.IsRunning)
        {
            parts.Add($"当前动作 {PetTab.CurrentAction}（{Pet.State}）");
        }

        if (_sizeChangePendingRestart)
        {
            parts.Add("尺寸/透明度：桌宠下次启动时生效");
        }

        StatusText = string.Join(" · ", parts);
        OnPropertyChanged(nameof(StatusText));
    }

    private void BuildCharacterCards()
    {
        CharacterCards.Clear();
        CharacterCards.Add(new CharacterCardViewModel(
            PuppyCharacter.Maltese,
            "PuppyMalteseAccentBrush",
            _artwork.MaltesePortrait));
        CharacterCards.Add(new CharacterCardViewModel(
            PuppyCharacter.GoldenRetriever,
            "PuppyGoldenAccentBrush",
            _artwork.GoldenPortrait));
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        foreach (var card in CharacterCards)
        {
            card.IsSelected = card.Character == _settings.SelectedCharacter;
        }
    }

    private void HookPet()
    {
        Pet.Notice += OnPetNotice;
    }

    private void UnhookPet()
    {
        Pet.Notice -= OnPetNotice;
    }

    private void OnPetNotice(string message)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(() => OnPetNotice(message)));
            return;
        }

        Report(NoticeKind.Info, message);
        UpdateStatus();
    }

    private void OnSettingsChanged(AppSettings settings)
    {
        // The newest snapshot is cached and applied once, at background
        // priority - no matter which thread raised the change.
        //
        // A full refresh for every single change is what made the panel
        // freeze: a slider drag produces dozens of changes, and each of them
        // pushed the whole settings snapshot through every tab.
        Interlocked.Exchange(ref _pendingSettings, settings);
        if (Interlocked.CompareExchange(ref _applyQueued, 1, 0) != 0)
        {
            return;
        }

        _dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() =>
            {
                Interlocked.Exchange(ref _applyQueued, 0);
                var newest = Interlocked.Exchange(ref _pendingSettings, null);
                if (newest is not null)
                {
                    ApplySettings(newest, fromStore: true);
                    UpdateStatus();
                }
            }));
    }

    /// <summary>
    /// Polls the pet's real state once a second.
    /// </summary>
    /// <remarks>
    /// The pet can be started and stopped from the tray, from the panel or
    /// from the command line. The panel therefore has to look at the pet
    /// itself instead of trusting its own last known state.
    /// </remarks>
    private void OnStatusTick(object? sender, EventArgs e) => SyncPetState();

    private void OnNoticeTimeout(object? sender, EventArgs e)
    {
        _noticeTimer?.Stop();
        Notice = null;
    }

    private void MarkSizeChange()
    {
        if (!Pet.IsRunning)
        {
            _sizeChangePendingRestart = true;
            UpdateStatus();
            PetTab.AppearanceNote = "已保存，桌宠下次启动时按这个大小/透明度出现。";
            return;
        }

        _sizeChangePendingRestart = false;
        UpdateStatus();
        PetTab.AppearanceNote = "已实时同步到桌面上的小狗。";
    }
}

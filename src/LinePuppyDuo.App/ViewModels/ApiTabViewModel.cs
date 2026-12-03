using System.Text;
using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;
using LinePuppyDuo.Core.Settings;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// One「常用模型」shortcut chip.
/// </summary>
/// <remarks>
/// Each preset owns its base URL because a model name without the matching
/// host is the single most common misconfiguration (a DeepSeek key pointed at
/// <c>api.openai.com</c> answers 404). Ported 1:1 from <c>MODEL_PRESETS</c> in
/// <c>MainActivity.kt</c>.
/// </remarks>
public sealed class ModelPreset
{
    /// <summary>Creates a preset.</summary>
    /// <param name="provider">The provider name, e.g. <c>DeepSeek</c>.</param>
    /// <param name="label">The chip label, i.e. the model name.</param>
    /// <param name="model">The model name to fill in.</param>
    /// <param name="baseUrl">The base URL to fill in at the same time.</param>
    /// <param name="hint">Extra hint shown as the tooltip.</param>
    public ModelPreset(string provider, string label, string model, string baseUrl, string hint)
    {
        Provider = provider;
        Label = label;
        Model = model;
        BaseUrl = baseUrl;
        Hint = hint;
    }

    /// <summary>The provider name.</summary>
    public string Provider { get; }

    /// <summary>The chip label.</summary>
    public string Label { get; }

    /// <summary>The model name to fill in.</summary>
    public string Model { get; }

    /// <summary>The base URL to fill in.</summary>
    public string BaseUrl { get; }

    /// <summary>Extra hint shown as the tooltip.</summary>
    public string Hint { get; }

    /// <summary>Tooltip: provider, model, endpoint and the extra hint.</summary>
    public string ToolTip => $"{Provider} · {Model}\n{BaseUrl}\n{Hint}";

    /// <summary>The built-in presets, in provider order.</summary>
    public static IReadOnlyList<ModelPreset> Defaults { get; } = new[]
    {
        new ModelPreset("OpenAI", "gpt-4o-mini", "gpt-4o-mini", "https://api.openai.com/v1",
            "OpenAI 的性价比之选，适合聊天。"),
        new ModelPreset("DeepSeek", "deepseek-chat", "deepseek-chat", "https://api.deepseek.com/v1",
            "DeepSeek 通用对话模型，中文表现好、价格低。"),
        new ModelPreset("Moonshot", "moonshot-v1-8k", "moonshot-v1-8k", "https://api.moonshot.cn/v1",
            "月之暗面 Kimi 的 8K 上下文模型。"),
        new ModelPreset("通义", "qwen-plus", "qwen-plus", "https://dashscope.aliyuncs.com/compatible-mode/v1",
            "阿里通义千问的 OpenAI 兼容入口。"),
        new ModelPreset("Ollama", "llama3", "llama3", "http://127.0.0.1:11434/v1",
            "本机 Ollama，无需 API Key（Base URL 可以随便填）。"),
    };
}

/// <summary>
/// The「API 配置」tab: endpoint, key, model, the two personas, the memory and
/// reminder switches and the connection test.
/// </summary>
/// <remarks>
/// <para>
/// Ported from the Kotlin <c>ApiTab</c> composable and
/// <c>MainViewModel.testConnection</c>. The test builds a throw away
/// <see cref="ChatRepository"/> from the <em>unsaved</em> editor values, so the
/// user can try an endpoint before committing it.
/// </para>
/// <para>
/// <b>API key handling:</b> the field shows an explicit mask
/// (<see cref="KeyMask"/>). When the user starts typing the mask disappears
/// and the typed characters are taken as the new key; clearing the field and
/// leaving it means "keep the stored key". The plaintext is never written to a
/// log line and never shown in a message.
/// </para>
/// </remarks>
public sealed class ApiTabViewModel : ObservableObject
{
    /// <summary>
    /// The fixed mask that is <em>shown</em> while the stored key is untouched.
    /// It is drawn by an overlay above the real (empty) entry box, so the
    /// plaintext key never reaches a WPF <see cref="System.Windows.Controls.TextBox"/>
    /// just to be masked again.
    /// </summary>
    public const string KeyMask = "••••••••（已保存，输入新 Key 替换）";

    /// <summary>The prompt the connection test sends.</summary>
    public const string TestPrompt = "在吗？用一句话回应我。";

    /// <summary>Overall budget of the connection test.</summary>
    private const int TestTimeoutMs = 30_000;

    private readonly MainViewModel _owner;

    private string _baseUrl = AppSettings.DefaultBaseUrl;
    private string _apiKey = string.Empty;
    private bool _showKeyMask;
    private string _modelName = AppSettings.DefaultModelName;
    private string _maltesePrompt = DefaultPersonas.MaltesePrompt;
    private string _goldenPrompt = DefaultPersonas.GoldenPrompt;
    private bool _memoryEnabled = true;
    private bool _reminderEnabled;
    private double _reminderMinutes = 30;
    private bool _isKeyVisible;
    private bool _hasStoredKey;
    private string _testStatus = string.Empty;
    private string _testDetail = string.Empty;
    private string _testReply = string.Empty;
    private ConnectionTestPhase _testPhase = ConnectionTestPhase.Idle;
    private bool _isBusy;

    /// <summary>Creates the tab.</summary>
    /// <param name="owner">The panel view model that owns the settings store.</param>
    public ApiTabViewModel(MainViewModel owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        PresetGroups = ModelPreset.Defaults
            .GroupBy(preset => preset.Provider)
            .Select(group => new PresetGroup(group.Key, group.ToList()))
            .ToList();

        ApplyPresetCommand = new RelayCommand(parameter =>
        {
            if (parameter is ModelPreset preset)
            {
                ApplyPreset(preset);
            }
            else if (parameter is string model &&
                     ModelPreset.Defaults.FirstOrDefault(p => p.Model == model) is { } found)
            {
                ApplyPreset(found);
            }
        });

        SaveCommand = new RelayCommand(Save, () => !_isBusy);
        TestCommand = new RelayCommand(RunTest, () => !_isBusy);
        ResetPromptsCommand = new RelayCommand(ResetPrompts);
        ClearKeyCommand = new RelayCommand(ClearKey);
        ToggleKeyVisibilityCommand = new RelayCommand(() => IsKeyVisible = !IsKeyVisible);
        ResetTestCommand = new RelayCommand(() => ApplyPhase(ConnectionTestPhase.Idle));
        ToggleMemoryCommand = new RelayCommand(() => MemoryEnabled = !MemoryEnabled);
        ToggleReminderCommand = new RelayCommand(() => ReminderEnabled = !ReminderEnabled);
    }

    /// <summary>The preset chips, grouped by provider.</summary>
    public IReadOnlyList<PresetGroup> PresetGroups { get; }

    /// <summary>Fills a preset (model and base URL) into the editor.</summary>
    public RelayCommand ApplyPresetCommand { get; }

    /// <summary>Writes the editor into the settings store.</summary>
    public RelayCommand SaveCommand { get; }

    /// <summary>Runs the connection test.</summary>
    public RelayCommand TestCommand { get; }

    /// <summary>Restores both built-in personas.</summary>
    public RelayCommand ResetPromptsCommand { get; }

    /// <summary>Forgets the stored key (a blank save removes it).</summary>
    public RelayCommand ClearKeyCommand { get; }

    /// <summary>Shows or hides the typed API key.</summary>
    public RelayCommand ToggleKeyVisibilityCommand { get; }

    /// <summary>Clears the last test result.</summary>
    public RelayCommand ResetTestCommand { get; }

    /// <summary>Flips the memory switch.</summary>
    public RelayCommand ToggleMemoryCommand { get; }

    /// <summary>Flips the reminder switch.</summary>
    public RelayCommand ToggleReminderCommand { get; }

    /// <summary>OpenAI-compatible endpoint.</summary>
    public string BaseUrl
    {
        get => _baseUrl;
        set
        {
            if (SetProperty(ref _baseUrl, value))
            {
                OnEditorChanged();
            }
        }
    }

    /// <summary>
    /// The newly typed API key. Empty while the stored key is in use - the
    /// view overlays <see cref="KeyMask"/> on top of the empty box then.
    /// </summary>
    public string ApiKey
    {
        get => _apiKey;
        set
        {
            if (!SetProperty(ref _apiKey, value ?? string.Empty))
            {
                return;
            }

            ShowKeyMask = _apiKey.Length == 0 && _hasStoredKey;
            OnPropertyChanged(nameof(KeyStateText));
            OnEditorChanged();
        }
    }

    /// <summary>True while the「已保存」mask is drawn over the key box.</summary>
    public bool ShowKeyMask
    {
        get => _showKeyMask;
        private set => SetProperty(ref _showKeyMask, value);
    }

    /// <summary>
    /// The mask text drawn over the empty key box while a key is stored.
    /// </summary>
    /// <remarks>
    /// Exposed as an instance property (instead of an <c>x:Static</c> const
    /// reference in XAML) so the view only ever needs a plain binding: a
    /// markup extension that fails would only be evaluated when the tab is
    /// first rendered, which turns an unusable tab into an app crash.
    /// </remarks>
    public string KeyMaskText => KeyMask;

    /// <summary>Short description of the key field state.</summary>
    public string KeyStateText => _hasStoredKey
        ? (_apiKey.Length > 0 ? "将替换已保存的 Key（点保存生效）" : "已保存（DPAPI 加密）")
        : (_apiKey.Length > 0 ? "未保存" : "未配置");

    /// <summary>Model name, e.g. <c>gpt-4o-mini</c>.</summary>
    public string ModelName
    {
        get => _modelName;
        set
        {
            if (SetProperty(ref _modelName, value))
            {
                OnEditorChanged();
            }
        }
    }

    /// <summary>The Maltese system prompt.</summary>
    public string MaltesePrompt
    {
        get => _maltesePrompt;
        set
        {
            if (SetProperty(ref _maltesePrompt, value ?? string.Empty))
            {
                OnEditorChanged();
            }
        }
    }

    /// <summary>The golden retriever system prompt.</summary>
    public string GoldenPrompt
    {
        get => _goldenPrompt;
        set
        {
            if (SetProperty(ref _goldenPrompt, value ?? string.Empty))
            {
                OnEditorChanged();
            }
        }
    }

    /// <summary>Whether recent chat history is fed back into the request.</summary>
    public bool MemoryEnabled
    {
        get => _memoryEnabled;
        set
        {
            if (!SetProperty(ref _memoryEnabled, value) || _owner.IsApplyingSettings)
            {
                return;
            }

            _owner.ChangeMemoryEnabled(value);
        }
    }

    /// <summary>Whether the pet proactively reminds the user.</summary>
    public bool ReminderEnabled
    {
        get => _reminderEnabled;
        set
        {
            if (!SetProperty(ref _reminderEnabled, value) || _owner.IsApplyingSettings)
            {
                return;
            }

            if (value)
            {
                _owner.Report(
                    NoticeKind.Warning,
                    "定时提醒已保存，但提醒调度要在 P7 才接上，目前不会真的弹出来。");
            }

            _owner.ChangeReminderEnabled(value);
        }
    }

    /// <summary>The reminder interval in minutes (5 - 240).</summary>
    public double ReminderMinutes
    {
        get => _reminderMinutes;
        set
        {
            var clamped = Math.Clamp(
                Math.Round(value),
                AppSettings.MinReminderMinutes,
                AppSettings.MaxReminderMinutes);
            if (!SetProperty(ref _reminderMinutes, clamped))
            {
                return;
            }

            OnPropertyChanged(nameof(ReminderMinutesLabel));

            if (!_owner.IsApplyingSettings)
            {
                _owner.ChangeReminderMinutes((int)clamped);
            }
        }
    }

    /// <summary>"30 分钟".</summary>
    public string ReminderMinutesLabel => $"{_reminderMinutes:0} 分钟";

    /// <summary>Shows or hides the key the user just typed.</summary>
    public bool IsKeyVisible
    {
        get => _isKeyVisible;
        set
        {
            if (SetProperty(ref _isKeyVisible, value))
            {
                OnPropertyChanged(nameof(KeyToggleText));
            }
        }
    }

    /// <summary>"显示" / "隐藏".</summary>
    public string KeyToggleText => _isKeyVisible ? "隐藏" : "显示";

    /// <summary>One line explaining where the key lives.</summary>
    public string KeyHint { get; } = "保存在本机 %APPDATA%\\LinePuppyDuo\\secret.json，DPAPI 加密，只有当前 Windows 账户能解密。";

    /// <summary>Human readable state of the connection test.</summary>
    public string TestStatus
    {
        get => _testStatus;
        private set => SetProperty(ref _testStatus, value);
    }

    /// <summary>Latency line: first token / total.</summary>
    public string TestDetail
    {
        get => _testDetail;
        private set => SetProperty(ref _testDetail, value);
    }

    /// <summary>The model's answer, or the friendly failure bubble.</summary>
    public string TestReply
    {
        get => _testReply;
        private set => SetProperty(ref _testReply, value);
    }

    /// <summary>Where the test stands.</summary>
    public ConnectionTestPhase TestPhase
    {
        get => _testPhase;
        private set
        {
            if (!SetProperty(ref _testPhase, value))
            {
                return;
            }

            OnPropertiesChanged(
                nameof(HasTestResult),
                nameof(TestBrushKey),
                nameof(TestAccentBrushKey),
                nameof(TestButtonText));
        }
    }

    /// <summary>True when there is a result to show.</summary>
    public bool HasTestResult => _testPhase != ConnectionTestPhase.Idle;

    /// <summary>True while the request is in flight.</summary>
    public bool IsTesting => _testPhase == ConnectionTestPhase.Testing;

    /// <summary>Resource key of the result card background.</summary>
    public string TestBrushKey => _testPhase switch
    {
        ConnectionTestPhase.Success => "PuppySuccessSurfaceBrush",
        ConnectionTestPhase.Failure => "PuppyErrorSurfaceBrush",
        _ => "PuppySurfaceAltBrush",
    };

    /// <summary>Resource key of the result card text.</summary>
    public string TestAccentBrushKey => _testPhase switch
    {
        ConnectionTestPhase.Success => "PuppySuccessBrush",
        ConnectionTestPhase.Failure => "PuppyErrorBrush",
        _ => "PuppyMutedBrush",
    };

    /// <summary>True while a save or a test is running.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertiesChanged(nameof(StatusLine), nameof(IsBusy));
            }
        }
    }

    /// <summary>"测试连接" / "正在连接模型…".</summary>
    public string TestButtonText =>
        _testPhase == ConnectionTestPhase.Testing ? "正在连接模型…" : "测试连接";

    /// <summary>Status line under the buttons.</summary>
    public string StatusLine => $"当前模型：{_modelName}";

    /// <summary>
    /// The effective plaintext key: the typed value when the user edited the
    /// field, otherwise the key already stored.
    /// </summary>
    /// <param name="fieldText">The current content of the key box.</param>
    /// <param name="settings">The settings snapshot.</param>
    public static string EffectiveKey(string fieldText, AppSettings settings)
    {
        if (string.IsNullOrEmpty(fieldText))
        {
            return settings.ApiKey;
        }

        return fieldText.Trim();
    }

    /// <summary>Applies a settings snapshot to the editor.</summary>
    /// <param name="settings">The newest snapshot.</param>
    public void ApplySettings(AppSettings settings)
    {
        BaseUrl = settings.BaseUrl;
        ModelName = settings.ModelName;
        MaltesePrompt = settings.MalteseSystemPrompt;
        GoldenPrompt = settings.GoldenRetrieverSystemPrompt;
        MemoryEnabled = settings.MemoryEnabled;
        ReminderEnabled = settings.ReminderEnabled;
        ReminderMinutes = settings.ReminderIntervalMinutes;

        _hasStoredKey = !string.IsNullOrEmpty(settings.ApiKey) || !string.IsNullOrEmpty(settings.ApiKeyCipher);

        // The stored key is never pushed back into the text box; the box stays
        // empty and the mask overlay explains why.
        _apiKey = string.Empty;
        OnPropertyChanged(nameof(ApiKey));
        ShowKeyMask = _hasStoredKey;
        OnPropertyChanged(nameof(KeyStateText));
    }

    /// <summary>Fills a preset: model name and the matching base URL.</summary>
    /// <param name="preset">The preset.</param>
    public void ApplyPreset(ModelPreset preset)
    {
        ModelName = preset.Model;
        BaseUrl = preset.BaseUrl;
        _owner.Report(NoticeKind.Info, $"已填入 {preset.Provider} · {preset.Model}（记得保存）");
    }

    /// <summary>Forgets the stored key on the next save.</summary>
    public void ClearKey()
    {
        ApiKey = string.Empty;
        _hasStoredKey = false;
        ShowKeyMask = false;
        OnPropertyChanged(nameof(KeyStateText));
        _owner.Report(NoticeKind.Info, "Key 已清空，点「保存配置」后才会真正删除。");
    }

    /// <summary>Restores the two built-in personas.</summary>
    public void ResetPrompts()
    {
        MaltesePrompt = DefaultPersonas.MaltesePrompt;
        GoldenPrompt = DefaultPersonas.GoldenPrompt;
        _owner.Report(NoticeKind.Info, "已恢复内置双人设，记得点「保存配置」。");
    }

    /// <summary>
    /// Saves the editor through the settings store.
    /// </summary>
    public void Save()
    {
        try
        {
            var key = EffectiveKey(_apiKey, _owner.CurrentSettings);
            _owner.SaveApiSettings(_baseUrl, key, _modelName, _maltesePrompt, _goldenPrompt);

            // The refresh goes through the owner: its ApplySettings() sets the
            // "applying" flag, and that keeps the switches below from writing
            // the values straight back into the store (which would start a
            // second round of writes and a second toast).
            _owner.ApplySettings(_owner.CurrentSettings, fromStore: true);
            _owner.Report(NoticeKind.Success, "API 配置已保存到本机（Key 已加密）。");
        }
        catch (Exception exception)
        {
            _owner.Report(NoticeKind.Error, $"保存失败：{exception.Message}");
        }
    }

    /// <summary>
    /// Runs the connection test from the command.
    /// </summary>
    /// <remarks>
    /// The task is observed here: a fire-and-forget task that faults would be
    /// swallowed, and the panel would simply stop reacting - the button would
    /// stay disabled and no error would be shown.
    /// </remarks>
    private async void RunTest()
    {
        try
        {
            await TestAsync();
        }
        catch (Exception exception)
        {
            IsBusy = false;
            _owner.Report(NoticeKind.Error, $"连接测试出错了：{exception.Message}");
        }
    }

    /// <summary>
    /// Runs the connection test with the current editor values.
    /// </summary>
    /// <returns>The task, so a test can be awaited (used by the smoke run).</returns>
    public async Task TestAsync()
    {
        if (_isBusy)
        {
            return;
        }

        var settings = _owner.CurrentSettings;
        var key = EffectiveKey(_apiKey, settings);

        // The editor values may be null (a binding that hands over null, a
        // settings file without the key). Trimming them would throw before
        // the try block below - and the button would stay disabled forever.
        ApiConfig config;
        try
        {
            config = new ApiConfig
            {
                BaseUrl = (_baseUrl ?? string.Empty).Trim(),
                ApiKey = key,
                Model = (_modelName ?? string.Empty).Trim(),
                MalteseSystemPrompt = string.IsNullOrWhiteSpace(_maltesePrompt)
                    ? DefaultPersonas.MaltesePrompt
                    : _maltesePrompt,
                GoldenSystemPrompt = string.IsNullOrWhiteSpace(_goldenPrompt)
                    ? DefaultPersonas.GoldenPrompt
                    : _goldenPrompt,
            };
        }
        catch (Exception exception)
        {
            IsBusy = false;
            ApplyPhase(ConnectionTestPhase.Failure);
            TestStatus = FriendlyError.For(settings.SelectedCharacter, ChatErrorKind.InvalidUrl);
            TestDetail = $"技术细节：{exception.GetType().Name}: {exception.Message}";
            _owner.Report(NoticeKind.Error, "连接测试没法开始，配置有问题。");
            return;
        }

        var character = settings.SelectedCharacter;

        IsBusy = true;
        ApplyPhase(ConnectionTestPhase.Testing);
        TestStatus = "正在连接模型…";
        TestDetail = string.Empty;
        TestReply = string.Empty;

        var reply = new StringBuilder();
        var failure = string.Empty;
        var technical = string.Empty;
        long firstTokenMs = 0;
        var success = false;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var timeout = new CancellationTokenSource(TestTimeoutMs);

        try
        {
            var repository = new ChatRepository(
                new StaticChatSettings(config, settings.MemoryEnabled),
                timeProvider: () => DateTime.Now.ToString("HH:mm"));

            var request = new[] { new ChatMessage(ChatRole.User, TestPrompt) };
            await foreach (var chunk in repository
                               .StreamOnceAsync(config, request, timeout.Token)
                               .ConfigureAwait(true))
            {
                if (firstTokenMs == 0)
                {
                    firstTokenMs = clock.ElapsedMilliseconds;
                }

                reply.Append(chunk);
            }

            success = reply.Length > 0;
            if (!success)
            {
                failure = FriendlyError.For(character, ChatErrorKind.EmptyResponse);
                technical = "EMPTY_RESPONSE";
            }
        }
        catch (OperationCanceledException)
        {
            failure = $"{FriendlyError.For(character, ChatErrorKind.Timeout)}（超时 {TestTimeoutMs / 1000} 秒）";
            technical = $"TIMEOUT after {TestTimeoutMs}ms";
        }
        catch (Exception exception)
        {
            var kind = Classify(exception);
            failure = FriendlyError.For(character, kind);
            technical = $"{exception.GetType().Name}: {exception.Message}";
        }
        finally
        {
            // The busy flag has to come back in every case: the save and test
            // buttons are disabled while it is set, so a forgotten reset would
            // disable the whole tab for good.
            clock.Stop();
            IsBusy = false;
        }

        var totalMs = clock.ElapsedMilliseconds;

        if (!string.IsNullOrEmpty(failure))
        {
            ApplyPhase(ConnectionTestPhase.Failure);
            TestStatus = failure;
            TestDetail = string.IsNullOrEmpty(technical) ? string.Empty : $"技术细节：{technical}";
            _owner.Report(NoticeKind.Error, "连接测试没成功，看看下面的提示。");
            return;
        }

        if (!success)
        {
            ApplyPhase(ConnectionTestPhase.Failure);
            TestStatus = FriendlyError.For(character, ChatErrorKind.EmptyResponse);
            TestDetail = "技术细节：EMPTY_RESPONSE";
            return;
        }

        ApplyPhase(ConnectionTestPhase.Success);
        TestStatus = $"{PuppyCharacterInfo.Label(character)} 回应了！";
        var shownFirst = firstTokenMs > 0 ? firstTokenMs : totalMs;
        TestDetail = $"连接成功 · 首字 {shownFirst}ms · 总 {totalMs}ms · {config.Model}";
        TestReply = reply.ToString().Trim();
        _owner.Report(NoticeKind.Success, $"连接成功（首字 {shownFirst}ms / 总 {totalMs}ms）。");
    }

    /// <summary>Maps a transport exception to a <see cref="ChatErrorKind"/>.</summary>
    /// <param name="exception">The exception.</param>
    public static ChatErrorKind Classify(Exception exception) => exception switch
    {
        TaskCanceledException or TimeoutException => ChatErrorKind.Timeout,
        System.Net.Http.HttpRequestException => ChatErrorKind.Network,
        System.Net.Sockets.SocketException => ChatErrorKind.Network,
        UriFormatException => ChatErrorKind.InvalidUrl,
        _ => ChatErrorKind.Network,
    };

    private void ApplyPhase(ConnectionTestPhase phase)
    {
        TestPhase = phase;
        OnPropertyChanged(nameof(IsTesting));
    }

    private void OnEditorChanged()
    {
        // Editing the inputs after a test makes the old result stale.
        if (_testPhase is ConnectionTestPhase.Success or ConnectionTestPhase.Failure)
        {
            ApplyPhase(ConnectionTestPhase.Idle);
        }

        OnPropertyChanged(nameof(StatusLine));
    }
}

/// <summary>One provider row of the preset chips.</summary>
public sealed class PresetGroup
{
    /// <summary>Creates a group.</summary>
    /// <param name="provider">The provider name.</param>
    /// <param name="presets">The presets of that provider.</param>
    public PresetGroup(string provider, IReadOnlyList<ModelPreset> presets)
    {
        Provider = provider;
        Presets = presets;
    }

    /// <summary>The provider name.</summary>
    public string Provider { get; }

    /// <summary>The presets of that provider.</summary>
    public IReadOnlyList<ModelPreset> Presets { get; }
}

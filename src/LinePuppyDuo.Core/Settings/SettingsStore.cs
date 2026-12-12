using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Settings;

/// <summary>
/// The single persistent source of truth for the control panel, the overlay
/// window and the chat repository.
/// </summary>
/// <remarks>
/// <para>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/SettingsDataStore.kt</c>.
/// The Kotlin original stores everything in a Preferences DataStore; the
/// Windows port uses two plain files:
/// </para>
/// <list type="bullet">
/// <item><description>
/// <c>%APPDATA%\LinePuppyDuo\settings.json</c> - every ordinary setting.
/// </description></item>
/// <item><description>
/// <c>%APPDATA%\LinePuppyDuo\secret.json</c> - the encrypted API key. It lives
/// in a <b>separate</b> file so that a single backup rule can exclude the
/// whole file from cloud backup and from device transfer, exactly like the
/// Kotlin original does with <c>pet_secret.preferences_pb</c>.
/// </description></item>
/// </list>
/// <para>
/// The key names of the Kotlin preference keys are kept unchanged
/// (<c>character</c>, <c>size_scale</c>, <c>alpha</c>, <c>auto_walk</c>,
/// <c>memory_enabled</c>, <c>reminder_enabled</c>,
/// <c>reminder_interval_minutes</c>, <c>base_url</c>, <c>model_name</c>,
/// <c>maltese_system_prompt</c>, <c>golden_retriever_system_prompt</c>,
/// <c>api_key</c> and <c>api_key_cipher</c>).
/// </para>
/// <para>
/// The Kotlin original publishes the settings as a <c>Flow</c> that is
/// combined from the settings file and the secret file; the Windows port
/// publishes <see cref="Changed"/> instead, so that the overlay window can
/// react to a change immediately.
/// </para>
/// </remarks>
public sealed class SettingsStore
{
    /// <summary>Name of the folder below <c>%APPDATA%</c>.</summary>
    public const string DirectoryName = "LinePuppyDuo";

    /// <summary>Name of the file that holds the ordinary settings.</summary>
    public const string SettingsFileName = "settings.json";

    /// <summary>Name of the file that holds the encrypted secret.</summary>
    public const string SecretFileName = "secret.json";

    // The preference keys of the Kotlin original.
    private const string KeyCharacter = "character";
    private const string KeyScale = "size_scale";
    private const string KeyAlpha = "alpha";
    private const string KeyAutoWalk = "auto_walk";
    private const string KeyUse3DArtwork = "use_3d_artwork";
    private const string KeyMemory = "memory_enabled";
    private const string KeyReminderEnabled = "reminder_enabled";
    private const string KeyReminderInterval = "reminder_interval_minutes";
    private const string KeyBaseUrl = "base_url";
    private const string KeyModel = "model_name";
    private const string KeyMaltesePrompt = "maltese_system_prompt";
    private const string KeyGoldenPrompt = "golden_retriever_system_prompt";

    /// <summary>
    /// Legacy plaintext entry of the settings file (written by versions
    /// before v1.5.3). Only read for the migration, never written.
    /// </summary>
    private const string KeyLegacyApiKey = "api_key";

    /// <summary>Encrypted API key, stored in the separate secret file.</summary>
    private const string KeyApiKeySecret = "api_key_cipher";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _settingsPath;
    private readonly string _secretPath;
    private readonly ISecretProtector? _defaultProtector;
    private readonly object _gate = new();

    private AppSettings _current;

    /// <summary>One-shot migration scope (legacy plaintext key -> encrypted secret).</summary>
    private int _migrationStarted;

    /// <summary>
    /// Creates a store.
    /// </summary>
    /// <param name="directory">
    /// The folder that holds the two files. When <c>null</c>,
    /// <c>%APPDATA%\LinePuppyDuo</c> is used.
    /// </param>
    /// <param name="protector">
    /// The protector used to encrypt and decrypt the API key. When
    /// <c>null</c>, every secret operation fails closed (the API key is then
    /// never stored).
    /// </param>
    public SettingsStore(string? directory = null, ISecretProtector? protector = null)
    {
        var target = string.IsNullOrEmpty(directory) ? DefaultDirectory() : directory!;
        _settingsPath = Path.Combine(target, SettingsFileName);
        _secretPath = Path.Combine(target, SecretFileName);
        _defaultProtector = protector;

        try
        {
            Directory.CreateDirectory(target);
        }
        catch (IOException)
        {
            // The store still works as a read only view; saving will fail
            // later on with a regular I/O exception.
        }
        catch (UnauthorizedAccessException)
        {
        }

        _current = LoadCore();
    }

    /// <summary>
    /// Raised whenever the settings change, so that the overlay window and
    /// the control panel can update themselves in real time.
    /// </summary>
    /// <remarks>
    /// The Android original relies on a <c>Flow</c> that is combined from the
    /// settings file and the secret file; the event carries the same
    /// information: the complete, newest snapshot.
    /// </remarks>
    public event Action<AppSettings>? Changed;

    /// <summary>The path of the ordinary settings file.</summary>
    public string SettingsPath => _settingsPath;

    /// <summary>The path of the separate secret file.</summary>
    public string SecretPath => _secretPath;

    /// <summary>The newest snapshot of the settings.</summary>
    public AppSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>The default folder that holds the settings files.</summary>
    public static string DefaultDirectory()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrEmpty(appData))
        {
            appData = AppContext.BaseDirectory;
        }

        return Path.Combine(appData, DirectoryName);
    }

    /// <summary>
    /// Reads the settings from disk.
    /// </summary>
    /// <returns>
    /// The stored settings, or the defaults when the files are missing or
    /// corrupted. The method never throws.
    /// </returns>
    public AppSettings Load()
    {
        lock (_gate)
        {
            _current = LoadCore();
            return _current;
        }
    }

    /// <summary>
    /// Writes the given snapshot to disk.
    /// </summary>
    /// <remarks>
    /// The plaintext API key is never written to the settings file. When the
    /// snapshot carries a key but no cipher, the key is encrypted with the
    /// default protector first - if that fails the key is dropped, exactly
    /// like the Kotlin original fails closed.
    /// </remarks>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        AppSettings next;
        lock (_gate)
        {
            next = PrepareForSave(settings);
            PersistCore(next);
            _current = next;
        }

        RaiseChanged(next);
    }

    /// <summary>Selects the character.</summary>
    public void SetCharacter(PuppyCharacter character) =>
        Update(settings => settings with { SelectedCharacter = character });

    /// <summary>
    /// Sets the size of the pet. The value is clamped to
    /// 0.5 - 1.5.
    /// </summary>
    public void SetPetScale(float scale) =>
        Update(settings => settings with
        {
            PetScale = Clamp(scale, AppSettings.MinScale, AppSettings.MaxScale),
        });

    /// <summary>
    /// Sets the opacity of the pet. The value is clamped to 0.3 - 1.0.
    /// </summary>
    public void SetPetAlpha(float alpha) =>
        Update(settings => settings with
        {
            PetAlpha = Clamp(alpha, AppSettings.MinAlpha, AppSettings.MaxAlpha),
        });

    /// <summary>Enables or disables the autonomous walk.</summary>
    public void SetAutonomousWalkEnabled(bool enabled) =>
        Update(settings => settings with { AutonomousWalkEnabled = enabled });

    /// <summary>Switches between the 3D puppy and the flat cutout artwork.</summary>
    public void SetUse3DArtwork(bool enabled) =>
        Update(settings => settings with { Use3DArtwork = enabled });

    /// <summary>Enables or disables the memory mode.</summary>
    public void SetMemoryEnabled(bool enabled) =>
        Update(settings => settings with { MemoryEnabled = enabled });

    /// <summary>Enables or disables the proactive reminder.</summary>
    public void SetReminderEnabled(bool enabled) =>
        Update(settings => settings with { ReminderEnabled = enabled });

    /// <summary>
    /// Sets the interval of the proactive reminder. The value is clamped to
    /// 5 - 240 minutes.
    /// </summary>
    public void SetReminderInterval(int minutes) =>
        Update(settings => settings with
        {
            ReminderIntervalMinutes = Clamp(
                minutes,
                AppSettings.MinReminderMinutes,
                AppSettings.MaxReminderMinutes),
        });

    /// <summary>
    /// Saves the endpoint, the API key and the two system prompts.
    /// </summary>
    /// <remarks>
    /// Ported 1:1 from <c>SettingsDataStore.saveApiSettings()</c>: the key is
    /// encrypted before it ever touches the disk, a blank prompt falls back to
    /// the built-in default and the plaintext key is removed from the
    /// settings file.
    /// </remarks>
    /// <param name="baseUrl">The endpoint; it is trimmed.</param>
    /// <param name="apiKey">The key; it is trimmed and encrypted.</param>
    /// <param name="modelName">The model; it is trimmed.</param>
    /// <param name="malteseSystemPrompt">The Maltese prompt; blank falls back to the default.</param>
    /// <param name="goldenRetrieverSystemPrompt">The golden retriever prompt; blank falls back to the default.</param>
    /// <param name="protector">
    /// The protector to use. When <c>null</c>, the protector of the
    /// constructor is used.
    /// </param>
    public void SaveApiSettings(
        string baseUrl,
        string apiKey,
        string modelName,
        string malteseSystemPrompt,
        string goldenRetrieverSystemPrompt,
        ISecretProtector? protector = null)
    {
        var effectiveProtector = protector ?? _defaultProtector ?? NullSecretProtector.Instance;

        AppSettings next;
        lock (_gate)
        {
            var trimmedKey = (apiKey ?? string.Empty).Trim();

            // v1.5.3: the key is encrypted before it ever touches the disk.
            var cipher = SecretPayload.Protect(effectiveProtector, trimmedKey);

            next = _current with
            {
                BaseUrl = (baseUrl ?? string.Empty).Trim(),
                ModelName = (modelName ?? string.Empty).Trim(),
                MalteseSystemPrompt = string.IsNullOrWhiteSpace(malteseSystemPrompt)
                    ? AppSettings.DefaultMalteseSystemPrompt
                    : malteseSystemPrompt,
                GoldenRetrieverSystemPrompt = string.IsNullOrWhiteSpace(goldenRetrieverSystemPrompt)
                    ? AppSettings.DefaultGoldenSystemPrompt
                    : goldenRetrieverSystemPrompt,
                ApiKeyCipher = cipher,

                // Either the key was cleared or the protector refused to
                // encrypt - fail closed instead of storing plaintext.
                ApiKey = string.IsNullOrEmpty(cipher) ? string.Empty : trimmedKey,
            };

            PersistCore(next);
            _current = next;
        }

        RaiseChanged(next);
    }

    /// <summary>
    /// One-shot migration for installs that stored the API key in plaintext.
    /// </summary>
    /// <remarks>
    /// Ported 1:1 from <c>SettingsDataStore.migrateLegacyApiKey()</c>: the
    /// legacy value is encrypted into the secret file and the plaintext entry
    /// is deleted. Failures are swallowed - the legacy value stays readable as
    /// a fallback and the user can re-save the settings at any time. The
    /// migration runs at most once per store instance.
    /// </remarks>
    /// <param name="protector">
    /// The protector to use. When <c>null</c>, the protector of the
    /// constructor is used.
    /// </param>
    public void MigrateLegacyApiKey(ISecretProtector? protector = null)
    {
        // The flag is claimed before the work starts, so that a failing
        // migration is not retried.
        if (Interlocked.Exchange(ref _migrationStarted, 1) != 0)
        {
            return;
        }

        var effectiveProtector = protector ?? _defaultProtector ?? NullSecretProtector.Instance;
        var changed = false;

        try
        {
            lock (_gate)
            {
                var settingsRoot = ReadJson(_settingsPath);
                var legacy = ReadString(settingsRoot, KeyLegacyApiKey);
                if (legacy is null)
                {
                    return;
                }

                if (legacy.Length == 0)
                {
                    // Nothing worth migrating: drop the empty legacy entry.
                    RemoveLegacyApiKey();
                    changed = true;
                    return;
                }

                var cipher = SecretPayload.Protect(effectiveProtector, legacy);
                if (string.IsNullOrEmpty(cipher))
                {
                    // Protector unavailable: keep the legacy value so the
                    // user does not lose the key.
                    return;
                }

                var secretRoot = ReadJson(_secretPath);
                if (ReadString(secretRoot, KeyApiKeySecret) is null)
                {
                    WriteSecret(cipher);
                    changed = true;
                }

                RemoveLegacyApiKey();
                changed = true;
            }
        }
        catch
        {
            // Failures are swallowed - the legacy value stays readable.
            return;
        }

        if (changed)
        {
            AppSettings latest;
            lock (_gate)
            {
                latest = LoadCore();
                _current = latest;
            }

            RaiseChanged(latest);
        }
    }

    // ------------------------------------------------------------------
    // Internals
    // ------------------------------------------------------------------

    /// <summary>Applies a change, persists it and notifies the listeners.</summary>
    private void Update(Func<AppSettings, AppSettings> mutate)
    {
        AppSettings next;
        lock (_gate)
        {
            next = mutate(_current);
            PersistCore(next);
            _current = next;
        }

        RaiseChanged(next);
    }

    /// <summary>Raises <see cref="Changed"/> outside of the lock.</summary>
    private void RaiseChanged(AppSettings settings) => Changed?.Invoke(settings);

    /// <summary>
    /// Encrypts the plaintext key of a snapshot when it does not carry a
    /// cipher yet. The plaintext itself is never written to disk.
    /// </summary>
    private AppSettings PrepareForSave(AppSettings settings)
    {
        if (string.IsNullOrEmpty(settings.ApiKey) ||
            !string.IsNullOrEmpty(settings.ApiKeyCipher))
        {
            return settings;
        }

        var protector = _defaultProtector;
        if (protector is null)
        {
            return settings;
        }

        var cipher = SecretPayload.Protect(protector, settings.ApiKey);
        return string.IsNullOrEmpty(cipher)
            ? settings
            : settings with { ApiKeyCipher = cipher };
    }

    /// <summary>Writes both files: the secret first, the settings second.</summary>
    private void PersistCore(AppSettings settings)
    {
        WriteSecret(settings.ApiKeyCipher);
        WriteSettings(settings);
    }

    /// <summary>Writes the separate secret file.</summary>
    private void WriteSecret(string cipher)
    {
        var document = new SecretDocument
        {
            // An empty cipher removes the entry, exactly like the Kotlin
            // original removes the key from the secret DataStore.
            ApiKeyCipher = string.IsNullOrEmpty(cipher) ? null : cipher,
        };

        WriteAllTextAtomic(
            _secretPath,
            JsonSerializer.Serialize(document, SerializerOptions));
    }

    /// <summary>Writes the ordinary settings file.</summary>
    private void WriteSettings(AppSettings settings)
    {
        var document = new SettingsDocument
        {
            Character = PuppyCharacterInfo.ToStored(settings.SelectedCharacter),
            SizeScale = settings.PetScale,
            Alpha = settings.PetAlpha,
            AutoWalk = settings.AutonomousWalkEnabled,
            Use3DArtwork = settings.Use3DArtwork,
            MemoryEnabled = settings.MemoryEnabled,
            ReminderEnabled = settings.ReminderEnabled,
            ReminderIntervalMinutes = settings.ReminderIntervalMinutes,
            BaseUrl = settings.BaseUrl,
            ModelName = settings.ModelName,
            MalteseSystemPrompt = settings.MalteseSystemPrompt,
            GoldenRetrieverSystemPrompt = settings.GoldenRetrieverSystemPrompt,
        };

        // The plaintext key must never come back to the settings file.
        WriteAllTextAtomic(
            _settingsPath,
            JsonSerializer.Serialize(document, SerializerOptions));
    }

    /// <summary>
    /// Removes the legacy plaintext entry from the settings file, keeping
    /// every other entry untouched.
    /// </summary>
    private void RemoveLegacyApiKey()
    {
        var root = ReadJson(_settingsPath);
        if (root.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (!root.TryGetProperty(KeyLegacyApiKey, out _))
        {
            return;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var property in root.EnumerateObject())
            {
                if (property.NameEquals(KeyLegacyApiKey))
                {
                    continue;
                }

                property.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        WriteAllTextAtomic(_settingsPath, Encoding.UTF8.GetString(buffer.ToArray()));
    }

    /// <summary>Reads both files and builds the snapshot. Never throws.</summary>
    private AppSettings LoadCore()
    {
        var settingsRoot = ReadJson(_settingsPath);
        var secretRoot = ReadJson(_secretPath);

        var cipher = ReadString(secretRoot, KeyApiKeySecret);
        var legacyKey = ReadString(settingsRoot, KeyLegacyApiKey);
        var protector = _defaultProtector ?? NullSecretProtector.Instance;

        var maltesePrompt = ReadString(settingsRoot, KeyMaltesePrompt);
        var goldenPrompt = ReadString(settingsRoot, KeyGoldenPrompt);

        return new AppSettings
        {
            SelectedCharacter = PuppyCharacterInfo.FromStored(
                ReadString(settingsRoot, KeyCharacter)),
            PetScale = Clamp(
                ReadFloat(settingsRoot, KeyScale) ?? 1.0f,
                AppSettings.MinScale,
                AppSettings.MaxScale),
            PetAlpha = Clamp(
                ReadFloat(settingsRoot, KeyAlpha) ?? 1.0f,
                AppSettings.MinAlpha,
                AppSettings.MaxAlpha),
            AutonomousWalkEnabled = ReadBool(settingsRoot, KeyAutoWalk) ?? true,
            Use3DArtwork = ReadBool(settingsRoot, KeyUse3DArtwork) ?? true,
            MemoryEnabled = ReadBool(settingsRoot, KeyMemory) ?? true,
            ReminderEnabled = ReadBool(settingsRoot, KeyReminderEnabled) ?? false,
            ReminderIntervalMinutes = Clamp(
                ReadInt(settingsRoot, KeyReminderInterval) ?? 30,
                AppSettings.MinReminderMinutes,
                AppSettings.MaxReminderMinutes),
            BaseUrl = ReadString(settingsRoot, KeyBaseUrl) ?? AppSettings.DefaultBaseUrl,
            ApiKey = ResolveApiKey(cipher, legacyKey, protector),
            ApiKeyCipher = cipher ?? string.Empty,
            ModelName = ReadString(settingsRoot, KeyModel) ?? AppSettings.DefaultModelName,
            MalteseSystemPrompt = string.IsNullOrWhiteSpace(maltesePrompt)
                ? AppSettings.DefaultMalteseSystemPrompt
                : maltesePrompt,
            GoldenRetrieverSystemPrompt = string.IsNullOrWhiteSpace(goldenPrompt)
                ? AppSettings.DefaultGoldenSystemPrompt
                : goldenPrompt,
        };
    }

    /// <summary>
    /// Resolves the plaintext API key.
    /// </summary>
    /// <remarks>
    /// Preference order:
    /// <list type="number">
    /// <item><description>the encrypted secret of the secret file,</description></item>
    /// <item><description>
    /// the legacy plaintext entry of the settings file (only present on
    /// installs that predate v1.5.3; it is removed by
    /// <see cref="MigrateLegacyApiKey"/> and <see cref="SaveApiSettings"/>).
    /// </description></item>
    /// </list>
    /// A secret that cannot be decrypted degrades to an empty string - it
    /// never throws.
    /// </remarks>
    private static string ResolveApiKey(
        string? cipher,
        string? legacyKey,
        ISecretProtector protector)
    {
        if (!string.IsNullOrEmpty(cipher))
        {
            var decrypted = SecretPayload.Unprotect(protector, cipher);
            if (!string.IsNullOrEmpty(decrypted))
            {
                return decrypted;
            }
        }

        return legacyKey ?? string.Empty;
    }

    /// <summary>Reads a JSON file; a missing or broken file yields "nothing".</summary>
    private static JsonElement ReadJson(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return default;
            }

            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text))
            {
                return default;
            }

            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // A corrupted file is treated like an empty one.
            return default;
        }
        catch (IOException)
        {
            return default;
        }
        catch (UnauthorizedAccessException)
        {
            return default;
        }
        catch (ArgumentException)
        {
            // A file that was saved as UTF-16 with an unpaired surrogate makes
            // JsonDocument.Parse throw ArgumentException ("cannot transcode
            // invalid UTF-16 string to UTF-8 JSON text") instead of
            // JsonException. Without this catch the store's constructor would
            // throw and the application could not even start.
            return default;
        }
        catch (NotSupportedException)
        {
            // Same family of problem: the text cannot be transcoded at all.
            return default;
        }
    }

    /// <summary>Reads a string property; a missing or mistyped one yields null.</summary>
    private static string? ReadString(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    /// <summary>Reads a number property; a missing or mistyped one yields null.</summary>
    private static float? ReadFloat(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return value.TryGetSingle(out var number) ? number : null;
    }

    /// <summary>Reads an integer property; a missing or mistyped one yields null.</summary>
    private static int? ReadInt(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return value.TryGetInt32(out var number) ? number : null;
    }

    /// <summary>Reads a boolean property; a missing or mistyped one yields null.</summary>
    private static bool? ReadBool(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    /// <summary>Writes a file atomically: temporary file first, then move.</summary>
    private static void WriteAllTextAtomic(string path, string content)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory!);
        }

        var temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>The same clamping as Kotlin's <c>coerceIn</c>.</summary>
    private static float Clamp(float value, float min, float max)
    {
        if (value < min)
        {
            return min;
        }

        if (value > max)
        {
            return max;
        }

        return value;
    }

    /// <summary>The same clamping as Kotlin's <c>coerceIn</c>.</summary>
    private static int Clamp(int value, int min, int max)
    {
        if (value < min)
        {
            return min;
        }

        if (value > max)
        {
            return max;
        }

        return value;
    }

    /// <summary>The shape of <c>settings.json</c>.</summary>
    private sealed class SettingsDocument
    {
        [JsonPropertyName(KeyCharacter)]
        public string Character { get; set; } = "MALTESE";

        [JsonPropertyName(KeyScale)]
        public float SizeScale { get; set; } = 1.0f;

        [JsonPropertyName(KeyAlpha)]
        public float Alpha { get; set; } = 1.0f;

        [JsonPropertyName(KeyAutoWalk)]
        public bool AutoWalk { get; set; } = true;

        [JsonPropertyName(KeyUse3DArtwork)]
        public bool Use3DArtwork { get; set; } = true;

        [JsonPropertyName(KeyMemory)]
        public bool MemoryEnabled { get; set; } = true;

        [JsonPropertyName(KeyReminderEnabled)]
        public bool ReminderEnabled { get; set; }

        [JsonPropertyName(KeyReminderInterval)]
        public int ReminderIntervalMinutes { get; set; } = 30;

        [JsonPropertyName(KeyBaseUrl)]
        public string BaseUrl { get; set; } = AppSettings.DefaultBaseUrl;

        [JsonPropertyName(KeyModel)]
        public string ModelName { get; set; } = AppSettings.DefaultModelName;

        [JsonPropertyName(KeyMaltesePrompt)]
        public string MalteseSystemPrompt { get; set; } = AppSettings.DefaultMalteseSystemPrompt;

        [JsonPropertyName(KeyGoldenPrompt)]
        public string GoldenRetrieverSystemPrompt { get; set; } = AppSettings.DefaultGoldenSystemPrompt;
    }

    /// <summary>The shape of <c>secret.json</c>.</summary>
    private sealed class SecretDocument
    {
        [JsonPropertyName(KeyApiKeySecret)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ApiKeyCipher { get; set; }
    }
}

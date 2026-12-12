using System.Globalization;
using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Settings;

/// <summary>
/// Immutable snapshot of every user facing setting of the desktop pet.
///
/// <para>
/// Ported 1:1 from the <c>AppSettings</c> data class inside
/// <c>app/src/main/java/com/linepuppy/app/data/SettingsDataStore.kt</c>.
/// Every field, default and limit of the Kotlin original is kept as-is; the
/// Kotlin class is immutable as well, which is why this is a C# record with
/// init-only properties.
/// </para>
///
/// <para>
/// The Kotlin class is persisted through a Preferences DataStore; the Windows
/// port keeps the same key names but stores them in
/// <c>%APPDATA%\LinePuppyDuo\settings.json</c> (see
/// <see cref="SettingsStore"/>). The encrypted API key lives in a second,
/// separate file (<c>secret.json</c>) so that a single backup rule can exclude
/// the whole file.
/// </para>
/// </summary>
public sealed record AppSettings
{
    // ------------------------------------------------------------------
    // Limits - ported from SettingsDataStore.Companion, unchanged.
    // ------------------------------------------------------------------

    /// <summary>Smallest pet size the user may pick.</summary>
    public const float MinScale = 0.5f;

    /// <summary>Largest pet size the user may pick.</summary>
    public const float MaxScale = 1.5f;

    /// <summary>Most transparent the pet may become.</summary>
    public const float MinAlpha = 0.3f;

    /// <summary>Fully opaque - the largest alpha the user may pick.</summary>
    public const float MaxAlpha = 1.0f;

    /// <summary>Shortest reminder interval in minutes.</summary>
    public const int MinReminderMinutes = 5;

    /// <summary>Longest reminder interval in minutes.</summary>
    public const int MaxReminderMinutes = 240;

    /// <summary>Default OpenAI-compatible endpoint.</summary>
    public const string DefaultBaseUrl = ApiConfig.DefaultBaseUrl;

    /// <summary>Default model name.</summary>
    public const string DefaultModelName = ApiConfig.DefaultModel;

    /// <summary>Default system prompt of the Maltese puppy.</summary>
    public const string DefaultMalteseSystemPrompt = DefaultPersonas.MaltesePrompt;

    /// <summary>Default system prompt of the golden retriever puppy.</summary>
    public const string DefaultGoldenSystemPrompt = DefaultPersonas.GoldenPrompt;

    // ------------------------------------------------------------------
    // Fields - the Kotlin constructor parameters, in the same order.
    // ------------------------------------------------------------------

    /// <summary>The character the user picked.</summary>
    public PuppyCharacter SelectedCharacter { get; init; } = PuppyCharacter.Maltese;

    /// <summary>Size multiplier of the pet, clamped to 0.5 - 1.5.</summary>
    public float PetScale { get; init; } = 1.0f;

    /// <summary>Opacity of the pet, clamped to 0.3 - 1.0.</summary>
    public float PetAlpha { get; init; } = 1.0f;

    /// <summary>Whether the pet walks around on its own.</summary>
    public bool AutonomousWalkEnabled { get; init; } = true;

    /// <summary>
    /// Whether the pet is drawn with the 3D sprite sheets (rendered in
    /// Unreal) instead of the flat cutout artwork.
    /// </summary>
    /// <remarks>
    /// The 3D puppy carries the 13 state animations as sprite sheets; the
    /// flat artwork only fakes them with transforms and particles.
    /// </remarks>
    public bool Use3DArtwork { get; init; } = true;

    /// <summary>
    /// v1.5.2: memory mode feeds recent chat history back into AI requests.
    /// </summary>
    public bool MemoryEnabled { get; init; } = true;

    /// <summary>v1.5.2: proactive AI reminder, disabled by default.</summary>
    public bool ReminderEnabled { get; init; } = false;

    /// <summary>Interval of the proactive reminder in minutes (5 - 240).</summary>
    public int ReminderIntervalMinutes { get; init; } = 30;

    /// <summary>OpenAI-compatible endpoint.</summary>
    public string BaseUrl { get; init; } = DefaultBaseUrl;

    /// <summary>
    /// The resolved plaintext API key. Never persisted in this form - it is
    /// written to the dedicated secret file as an encrypted payload and
    /// decrypted again on load.
    /// </summary>
    public string ApiKey { get; init; } = string.Empty;

    /// <summary>The encrypted API key payload as it is stored on disk.</summary>
    public string ApiKeyCipher { get; init; } = string.Empty;

    /// <summary>Model name used for the requests.</summary>
    public string ModelName { get; init; } = DefaultModelName;

    /// <summary>Editable system prompt of the Maltese puppy.</summary>
    public string MalteseSystemPrompt { get; init; } = DefaultMalteseSystemPrompt;

    /// <summary>Editable system prompt of the golden retriever puppy.</summary>
    public string GoldenRetrieverSystemPrompt { get; init; } = DefaultGoldenSystemPrompt;

    /// <summary>
    /// Builds the endpoint configuration used by the network layer.
    /// </summary>
    /// <remarks>
    /// Ported 1:1 from <c>AppSettings.toApiConfig()</c>: only the five fields
    /// below are mapped, the remaining <see cref="ApiConfig"/> fields keep
    /// their own defaults (temperature 0.8, max tokens 180, timeout 30 s).
    /// </remarks>
    public ApiConfig ToApiConfig() => new()
    {
        BaseUrl = BaseUrl,
        ApiKey = ApiKey,
        Model = ModelName,
        MalteseSystemPrompt = MalteseSystemPrompt,
        GoldenSystemPrompt = GoldenRetrieverSystemPrompt,
    };

    /// <summary>
    /// The generated record <c>ToString()</c> would print the API key into
    /// logs and crash reports. Mask it explicitly.
    /// </summary>
    /// <remarks>
    /// v1.5.3 hardening of the Kotlin original: the same masking is applied
    /// there, and only the length of the two system prompts is printed.
    /// </remarks>
    public override string ToString() =>
        $"AppSettings(SelectedCharacter={SelectedCharacter}, PetScale={FormatFloat(PetScale)}, " +
        $"PetAlpha={FormatFloat(PetAlpha)}, AutonomousWalkEnabled={AutonomousWalkEnabled}, " +
        $"MemoryEnabled={MemoryEnabled}, ReminderEnabled={ReminderEnabled}, " +
        $"ReminderIntervalMinutes={ReminderIntervalMinutes}, BaseUrl={BaseUrl}, " +
        $"ApiKey={SecretMask.Masked}, ModelName={ModelName}, " +
        $"MalteseSystemPrompt={MalteseSystemPrompt.Length} chars, " +
        $"GoldenRetrieverSystemPrompt={GoldenRetrieverSystemPrompt.Length} chars)";

    /// <summary>
    /// Formats a float the way Kotlin's <c>Float.toString()</c> does: always
    /// with a decimal point, so that 1.0f prints as "1.0" and not as "1".
    /// </summary>
    private static string FormatFloat(float value) =>
        value.ToString("0.0###########", CultureInfo.InvariantCulture);
}

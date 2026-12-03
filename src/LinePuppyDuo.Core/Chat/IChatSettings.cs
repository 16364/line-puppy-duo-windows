using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Chat;

/// <summary>
/// The subset of the application settings that the chat layer needs.
///
/// The Kotlin original passes a <c>StateFlow&lt;AppSettings&gt;</c> into
/// <c>ChatRepository</c> and reads <c>settings.value.toApiConfig()</c> and
/// <c>settings.value.memoryEnabled</c>. The port keeps the same two pieces of
/// information but behind a small interface so that the core stays free of
/// any platform dependency.
/// </summary>
public interface IChatSettings
{
    /// <summary>
    /// The current API configuration.
    /// </summary>
    /// <returns>The configuration.</returns>
    ApiConfig ToApiConfig();

    /// <summary>
    /// Whether the memory mode is enabled. When it is off the request only
    /// contains the system prompt and the current message.
    /// </summary>
    bool MemoryEnabled { get; }
}

/// <summary>
/// A fixed set of chat settings, useful for tests and for the default
/// repository instance.
/// </summary>
public sealed class StaticChatSettings : IChatSettings
{
    private readonly ApiConfig _apiConfig;

    /// <summary>
    /// Creates the settings.
    /// </summary>
    /// <param name="apiConfig">The API configuration.</param>
    /// <param name="memoryEnabled">Whether the memory mode is enabled.</param>
    public StaticChatSettings(ApiConfig apiConfig, bool memoryEnabled = true)
    {
        _apiConfig = apiConfig ?? throw new ArgumentNullException(nameof(apiConfig));
        MemoryEnabled = memoryEnabled;
    }

    /// <inheritdoc />
    public bool MemoryEnabled { get; }

    /// <inheritdoc />
    public ApiConfig ToApiConfig() => _apiConfig;
}

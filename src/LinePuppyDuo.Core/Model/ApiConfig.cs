namespace LinePuppyDuo.Core.Model;

/// <summary>
/// Placeholder shown instead of a secret in logs and crash reports.
/// </summary>
public static class SecretMask
{
    public const string Masked = "***";
}

/// <summary>
/// OpenAI-compatible endpoint configuration.
///
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/model/ApiConfig.kt</c>.
/// </summary>
public sealed record ApiConfig
{
    public const string DefaultBaseUrl = "https://api.openai.com/v1";
    public const string DefaultModel = "gpt-4o-mini";

    public string BaseUrl { get; init; } = DefaultBaseUrl;

    public string ApiKey { get; init; } = string.Empty;

    public string Model { get; init; } = DefaultModel;

    public double Temperature { get; init; } = 0.8;

    public int MaxTokens { get; init; } = 180;

    public long TimeoutSeconds { get; init; } = 30;

    public string? MalteseSystemPrompt { get; init; }

    public string? GoldenSystemPrompt { get; init; }

    /// <summary>True when the endpoint, key and model are all filled in.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl)
        && !string.IsNullOrWhiteSpace(ApiKey)
        && !string.IsNullOrWhiteSpace(Model);

    /// <summary>
    /// The generated record <c>ToString()</c> would print the API key (and the
    /// long system prompts) into logs and crash reports. Mask the key and only
    /// report whether a prompt is present.
    /// </summary>
    public override string ToString() =>
        $"ApiConfig(BaseUrl={BaseUrl}, ApiKey={SecretMask.Masked}, Model={Model}, " +
        $"Temperature={Temperature}, MaxTokens={MaxTokens}, " +
        $"TimeoutSeconds={TimeoutSeconds}, " +
        $"MalteseSystemPrompt={(MalteseSystemPrompt is not null ? "<set>" : "<null>")}, " +
        $"GoldenSystemPrompt={(GoldenSystemPrompt is not null ? "<set>" : "<null>")})";
}

/// <summary>Implemented by the settings layer that owns the API configuration.</summary>
public interface IApiConfigProvider
{
    ApiConfig Load();
}

/// <summary>Static provider returning the built-in defaults.</summary>
public sealed class DefaultApiConfigProvider : IApiConfigProvider
{
    public ApiConfig Load() => new();
}

/// <summary>In-memory provider, useful for tests and for a settings preview.</summary>
public sealed class InMemoryApiConfigProvider : IApiConfigProvider
{
    private ApiConfig _config = new();

    public ApiConfig Config
    {
        get => Volatile.Read(ref _config);
        set => Volatile.Write(ref _config, value);
    }

    public ApiConfig Load() => Config;
}

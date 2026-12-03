using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Settings;
using Xunit;

namespace LinePuppyDuo.Tests.Settings;

/// <summary>
/// Guards the settings data class and the default personas.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/test/java/com/linepuppy/app/data/DefaultPersonasTest.kt</c>.
/// </remarks>
public class AppSettingsTest
{
    [Fact]
    public void default_personas_keep_placeholders_and_tag_rules()
    {
        foreach (var prompt in new[] { DefaultPersonas.MaltesePrompt, DefaultPersonas.GoldenPrompt })
        {
            Assert.Contains("{time}", prompt, System.StringComparison.Ordinal);
            Assert.Contains("{battery}", prompt, System.StringComparison.Ordinal);
            Assert.Contains("15~45", prompt, System.StringComparison.Ordinal);
            Assert.Contains("[SIGNATURE]", prompt, System.StringComparison.Ordinal);
        }

        Assert.Contains("马尔济斯", DefaultPersonas.MaltesePrompt, System.StringComparison.Ordinal);
        Assert.Contains("小金毛", DefaultPersonas.GoldenPrompt, System.StringComparison.Ordinal);
    }

    [Fact]
    public void settings_map_to_api_config()
    {
        var settings = new AppSettings
        {
            SelectedCharacter = PuppyCharacter.GoldenRetriever,
            BaseUrl = "https://api.deepseek.com/v1",
            ApiKey = "sk-test",
            ModelName = "deepseek-chat",
        };

        var config = settings.ToApiConfig();

        Assert.Equal("https://api.deepseek.com/v1", config.BaseUrl);
        Assert.Equal("sk-test", config.ApiKey);
        Assert.Equal("deepseek-chat", config.Model);
        Assert.Contains("马尔济斯", config.MalteseSystemPrompt!, System.StringComparison.Ordinal);
        Assert.Contains("小金毛", config.GoldenSystemPrompt!, System.StringComparison.Ordinal);
    }

    [Fact]
    public void the_defaults_match_the_kotlin_data_class()
    {
        var settings = new AppSettings();

        Assert.Equal(PuppyCharacter.Maltese, settings.SelectedCharacter);
        Assert.Equal(1.0f, settings.PetScale);
        Assert.Equal(1.0f, settings.PetAlpha);
        Assert.True(settings.AutonomousWalkEnabled);
        Assert.True(settings.MemoryEnabled);
        Assert.False(settings.ReminderEnabled);
        Assert.Equal(30, settings.ReminderIntervalMinutes);
        Assert.Equal("https://api.openai.com/v1", settings.BaseUrl);
        Assert.Equal("gpt-4o-mini", settings.ModelName);
        Assert.Equal(string.Empty, settings.ApiKey);
        Assert.Equal(string.Empty, settings.ApiKeyCipher);
        Assert.Equal(DefaultPersonas.MaltesePrompt, settings.MalteseSystemPrompt);
        Assert.Equal(DefaultPersonas.GoldenPrompt, settings.GoldenRetrieverSystemPrompt);
    }

    [Fact]
    public void the_limits_match_the_kotlin_companion_object()
    {
        Assert.Equal(0.5f, AppSettings.MinScale);
        Assert.Equal(1.5f, AppSettings.MaxScale);
        Assert.Equal(0.3f, AppSettings.MinAlpha);
        Assert.Equal(1.0f, AppSettings.MaxAlpha);
        Assert.Equal(5, AppSettings.MinReminderMinutes);
        Assert.Equal(240, AppSettings.MaxReminderMinutes);
    }

    [Fact]
    public void to_string_masks_the_api_key()
    {
        var settings = new AppSettings { ApiKey = "sk-secret-1234567890" };

        var text = settings.ToString();

        Assert.DoesNotContain("sk-secret-1234567890", text, System.StringComparison.Ordinal);
        Assert.Contains(SecretMask.Masked, text, System.StringComparison.Ordinal);
        Assert.Contains("chars", text, System.StringComparison.Ordinal);
    }

    [Fact]
    public void the_default_personas_match_the_kotlin_original()
    {
        Assert.Equal(
            Normalize(ExpectedDefaultPersonas.MaltesePrompt),
            Normalize(DefaultPersonas.MaltesePrompt));
        Assert.Equal(
            Normalize(ExpectedDefaultPersonas.GoldenPrompt),
            Normalize(DefaultPersonas.GoldenPrompt));
    }

    /// <summary>
    /// Removes the difference between CRLF and LF, so that the comparison does
    /// not depend on the line endings of the source file that holds the
    /// constant.
    /// </summary>
    private static string Normalize(string value) =>
        value.Replace("\r\n", "\n", System.StringComparison.Ordinal);
}

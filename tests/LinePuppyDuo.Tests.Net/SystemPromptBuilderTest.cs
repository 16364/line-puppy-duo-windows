using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Net;

/// <summary>
/// Locks the system prompt composition of <see cref="SystemPromptBuilder"/>:
/// persona selection, placeholder replacement, battery clamping and the
/// conditional <see cref="SystemPromptBuilder.OutputRules"/> guard.
/// </summary>
public class SystemPromptBuilderTest
{
    private const string Time = "21:32";
    private const int Battery = 76;

    [Fact]
    public void maltese_prompt_contains_persona_device_context_and_allowed_tags()
    {
        var prompt = SystemPromptBuilder.Build(PuppyCharacter.Maltese, new ApiConfig(), Battery, Time);
        Assert.Contains("马尔济斯", prompt, StringComparison.Ordinal);
        Assert.Contains(Time, prompt, StringComparison.Ordinal);
        Assert.Contains("76%", prompt, StringComparison.Ordinal);
        Assert.Contains("[SIGNATURE]", prompt, StringComparison.Ordinal);
        Assert.Contains("15~45", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void golden_prompt_uses_its_own_voice()
    {
        var prompt = SystemPromptBuilder.Build(PuppyCharacter.GoldenRetriever, new ApiConfig(), Battery, Time);
        Assert.Contains("暖黄色小金毛", prompt, StringComparison.Ordinal);
        Assert.Contains("大暖男", prompt, StringComparison.Ordinal);
        Assert.Contains("嘿嘿", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void custom_persona_overrides_the_default_but_keeps_rules()
    {
        var config = new ApiConfig { MalteseSystemPrompt = "你是一只测试小狗。" };
        var prompt = SystemPromptBuilder.Build(PuppyCharacter.Maltese, config, Battery, Time);
        Assert.Contains("你是一只测试小狗。", prompt, StringComparison.Ordinal);
        Assert.Contains("[HAPPY]", prompt, StringComparison.Ordinal);
        Assert.Contains("15~45", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void time_and_battery_placeholders_are_replaced()
    {
        var prompt = SystemPromptBuilder.Build(PuppyCharacter.Maltese, new ApiConfig(), Battery, Time);
        Assert.DoesNotContain("{time}", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("{battery}", prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, "0%")]
    [InlineData(0, "0%")]
    [InlineData(150, "100%")]
    [InlineData(76, "76%")]
    public void battery_is_clamped_to_the_zero_to_hundred_range(int battery, string expectedBatteryText)
    {
        var prompt = SystemPromptBuilder.Build(PuppyCharacter.Maltese, new ApiConfig(), battery, Time);
        Assert.Contains(expectedBatteryText, prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void needs_context_appends_the_device_context_when_a_custom_prompt_lacks_the_time()
    {
        var config = new ApiConfig
        {
            MalteseSystemPrompt = "你是一只测试小狗。必须用 [HAPPY] 开头，回复 15~45 个字。",
        };

        var prompt = SystemPromptBuilder.Build(PuppyCharacter.Maltese, config, Battery, Time);

        // The custom prompt has no {time}; the guard adds a Context block.
        Assert.Contains("当前时间：21:32，手机电量：76%。", prompt, StringComparison.Ordinal);
        Assert.Contains("你是一只测试小狗。", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void needs_rules_appends_output_rules_when_a_custom_prompt_lost_the_tags()
    {
        var config = new ApiConfig
        {
            GoldenSystemPrompt = "你是一只测试小金毛。现在是 21:32，手机电量 76%。",
        };

        var prompt = SystemPromptBuilder.Build(PuppyCharacter.GoldenRetriever, config, Battery, Time);

        Assert.Contains("回复要求：", prompt, StringComparison.Ordinal);
        Assert.Contains("[LAUGH]", prompt, StringComparison.Ordinal);
        Assert.Contains("15~45", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void a_complete_custom_prompt_is_not_padded()
    {
        var config = new ApiConfig
        {
            MalteseSystemPrompt = "当前时间：21:32，电量 76%。回复必须以 [HAPPY] 开头，控制在 15~45 字。",
        };

        var prompt = SystemPromptBuilder.Build(PuppyCharacter.Maltese, config, Battery, Time);

        Assert.DoesNotContain("回复要求：", prompt, StringComparison.Ordinal);
        Assert.Contains("当前时间：21:32，电量 76%。", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void default_persona_contains_the_output_rules_exactly_once()
    {
        var prompt = SystemPromptBuilder.Build(PuppyCharacter.Maltese, new ApiConfig(), Battery, Time);
        Assert.Equal(1, CountOccurrences(prompt, "15~45"));
        Assert.Equal(1, CountOccurrences(prompt, "[HAPPY]"));
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }
}

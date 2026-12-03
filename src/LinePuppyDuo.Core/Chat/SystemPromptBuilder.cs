using System.Globalization;
using System.Text;

using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Chat;

/// <summary>
/// Builds the system prompt of a request.
///
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/repository/ChatRepository.kt</c>.
/// </summary>
public static class SystemPromptBuilder
{
    /// <summary>
    /// The rules that are appended when a user edited prompt lost them.
    /// </summary>
    public const string OutputRules = """
        回复要求：
        1. 全文控制在 15~45 个汉字，口语化、短句、可爱，不要长篇解释。
        2. 必须以动作标签开头，标签只能是 [HAPPY] [TALKING] [EAT] [SLEEP] [DIZZY] [SIGNATURE] [JUMP] [SPIN] [WAVE] [LAUGH] 之一。
        3. 标签后直接写正文，不要解释标签，不要换行、列表或 Markdown。
        """;

    /// <summary>
    /// Builds the system prompt for a character.
    /// </summary>
    /// <param name="character">The pet that answers.</param>
    /// <param name="config">The configuration holding the custom prompts.</param>
    /// <param name="batteryLevel">The phone battery level in percent.</param>
    /// <param name="time">The current time, formatted as <c>HH:mm</c>.</param>
    /// <returns>The system prompt.</returns>
    public static string Build(
        PuppyCharacter character,
        ApiConfig config,
        int batteryLevel,
        string time)
    {
        var template = character switch
        {
            PuppyCharacter.Maltese => !string.IsNullOrWhiteSpace(config.MalteseSystemPrompt)
                ? config.MalteseSystemPrompt!
                : DefaultPersonas.MaltesePrompt,
            PuppyCharacter.GoldenRetriever => !string.IsNullOrWhiteSpace(config.GoldenSystemPrompt)
                ? config.GoldenSystemPrompt!
                : DefaultPersonas.GoldenPrompt,
            _ => DefaultPersonas.MaltesePrompt,
        };

        var battery = Math.Clamp(batteryLevel, 0, 100);
        var filled = template
            .Replace("{time}", time)
            .Replace("{battery}", battery.ToString(CultureInfo.InvariantCulture));

        // Default personas already contain the full rules and Context block.
        // Only append a guard when a user-edited prompt removed essential pieces.
        var needsContext = !filled.Contains(time, StringComparison.Ordinal);
        var needsRules = !filled.Contains("[HAPPY]", StringComparison.Ordinal)
            || !filled.Contains("15~45", StringComparison.Ordinal);

        var builder = new StringBuilder(filled);
        if (needsContext || needsRules)
        {
            builder.Append("\n\n");
            if (needsContext)
            {
                builder.Append("当前时间：");
                builder.Append(time);
                builder.Append("，手机电量：");
                builder.Append(battery);
                builder.Append("%。\n");
            }

            if (needsRules)
            {
                builder.Append(OutputRules);
            }
        }

        return builder.ToString();
    }
}

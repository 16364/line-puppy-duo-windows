namespace LinePuppyDuo.Core.Model;

/// <summary>
/// The three roles of a chat message. <see cref="WireName"/> is the value the
/// OpenAI-compatible API expects.
///
/// Ported 1:1 from <c>app/src/main/java/com/linepuppy/app/data/model/ChatMessage.kt</c>.
/// </summary>
public enum ChatRole
{
    System,
    User,
    Assistant,
}

/// <summary>Role helpers shared by the network and repository layers.</summary>
public static class ChatRoleExtensions
{
    public static string WireName(this ChatRole role) => role switch
    {
        ChatRole.System => "system",
        ChatRole.User => "user",
        ChatRole.Assistant => "assistant",
        _ => "user",
    };
}

/// <summary>One chat message.</summary>
/// <param name="Role">Who said it.</param>
/// <param name="Content">The text.</param>
public sealed record ChatMessage(ChatRole Role, string Content);

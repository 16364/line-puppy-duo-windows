using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Net;

/// <summary>
/// One event of a streaming chat answer.
///
/// The Kotlin original is a <c>sealed interface</c> with a <c>Tag</c>, a
/// <c>Delta</c>, a <c>Done</c> and an <c>Error</c> implementation; the C#
/// port keeps the same four cases with the same payload.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/network/OpenAiSseClient.kt</c>.
/// </remarks>
public abstract record ChatStreamEvent
{
    /// <summary>
    /// The pet animation that must be triggered for the answer.
    /// </summary>
    /// <param name="State">The animation state.</param>
    public sealed record Tag(PuppyState State) : ChatStreamEvent;

    /// <summary>
    /// A piece of the answer text.
    /// </summary>
    /// <param name="Text">The text chunk, never empty.</param>
    public sealed record Delta(string Text) : ChatStreamEvent;

    /// <summary>
    /// The end of the stream. The Kotlin original is a <c>data object</c>,
    /// i.e. a singleton without payload.
    /// </summary>
    public sealed record Done : ChatStreamEvent
    {
        /// <summary>The shared instance; records compare by value anyway.</summary>
        public static Done Instance { get; } = new();
    }

    /// <summary>
    /// A failure that ended the stream.
    /// </summary>
    /// <param name="Kind">The failure category.</param>
    /// <param name="Detail">Technical detail, e.g. the HTTP status line.</param>
    /// <param name="Message">
    /// The user facing text. <see langword="null"/> means "not decided yet";
    /// the repository fills in the in-character bubble.
    /// </param>
    public sealed record Error(ChatErrorKind Kind, string Detail = "", string? Message = null)
        : ChatStreamEvent;
}

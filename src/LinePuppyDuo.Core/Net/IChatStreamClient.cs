using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Net;

/// <summary>
/// A source of chat stream events.
///
/// The Kotlin original injects the concrete <c>OpenAiSseClient</c> into
/// <c>ChatRepository</c>; the port keeps that class but declares the seam as
/// an interface so the repository can be unit tested without a network.
/// </summary>
public interface IChatStreamClient
{
    /// <summary>
    /// Streams the assistant answer for the given messages.
    /// </summary>
    /// <param name="config">The endpoint configuration.</param>
    /// <param name="messages">The request messages.</param>
    /// <param name="cancellationToken">
    /// Cancelling the token aborts the HTTP request and closes the connection
    /// immediately.
    /// </param>
    /// <returns>The stream of events.</returns>
    IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ApiConfig config,
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken = default);
}

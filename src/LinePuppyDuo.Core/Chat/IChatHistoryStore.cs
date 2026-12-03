using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Chat;

/// <summary>
/// Persistence of the chat history ("memory").
///
/// The Kotlin original uses the Android <c>ChatHistoryStore</c>, a DataStore
/// backed class that lives in <c>com.linepuppy.app.data</c>. The port keeps
/// the same three operations behind an interface; the platform layer owns the
/// actual storage.
/// </summary>
public interface IChatHistoryStore
{
    /// <summary>
    /// Loads the persisted messages.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the load.</param>
    /// <returns>The persisted messages, oldest first.</returns>
    Task<IReadOnlyList<ChatMessage>> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Appends messages to the persisted history.
    /// </summary>
    /// <param name="messages">The messages to append.</param>
    /// <param name="cancellationToken">A token to cancel the write.</param>
    /// <returns>A task that completes when the messages were written.</returns>
    Task AppendAllAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes every persisted message.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the write.</param>
    /// <returns>A task that completes when the history was cleared.</returns>
    Task ClearAsync(CancellationToken cancellationToken = default);
}

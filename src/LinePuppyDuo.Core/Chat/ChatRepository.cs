using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;

namespace LinePuppyDuo.Core.Chat;

/// <summary>
/// Owns the two personas, the last six rounds of context, and the mapping from
/// technical failures to in-character bubbles.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/repository/ChatRepository.kt</c>.
/// </remarks>
public sealed class ChatRepository
{
    /// <summary>
    /// The in-memory request window: twelve messages, i.e. six rounds of
    /// user + assistant.
    /// </summary>
    public const int MaxHistoryMessages = 12;

    /// <summary>
    /// The overall budget of a single request.
    /// </summary>
    public const long RequestTimeoutMs = 180_000;

    private readonly IChatSettings _settings;
    private readonly IChatStreamClient _client;
    private readonly Func<int> _batteryLevelProvider;
    private readonly Func<string> _timeProvider;
    private readonly IChatHistoryStore? _historyStore;

    /// <summary>
    /// The in-memory request window.
    ///
    /// This used to be a plain <c>ArrayDeque</c>, which is not thread safe.
    /// The service restores the persisted history on the IO thread while the
    /// chat flow commits new rounds on the main thread, so the deque could be
    /// mutated concurrently and tear its internal array. The port keeps every
    /// read an atomic snapshot and every write atomic as well.
    /// </summary>
    private readonly object _historyGate = new();
    private List<ChatMessage> _history = new();

    /// <summary>
    /// Creates the repository.
    /// </summary>
    /// <param name="settings">The settings provider.</param>
    /// <param name="client">The streaming client.</param>
    /// <param name="batteryLevelProvider">Returns the phone battery level.</param>
    /// <param name="timeProvider">Returns the current time as <c>HH:mm</c>.</param>
    /// <param name="historyStore">The optional persistence of the history.</param>
    public ChatRepository(
        IChatSettings? settings = null,
        IChatStreamClient? client = null,
        Func<int>? batteryLevelProvider = null,
        Func<string>? timeProvider = null,
        IChatHistoryStore? historyStore = null)
    {
        _settings = settings ?? new StaticChatSettings(new ApiConfig());
        _client = client ?? new OpenAiSseClient();
        _batteryLevelProvider = batteryLevelProvider ?? (() => 100);
        _timeProvider = timeProvider ?? DefaultTimeProvider;
        _historyStore = historyStore;
    }

    /// <summary>
    /// An atomic snapshot of the in-memory request window.
    /// </summary>
    /// <returns>The messages, oldest first.</returns>
    public IReadOnlyList<ChatMessage> HistorySnapshot()
    {
        lock (_historyGate)
        {
            return _history.ToArray();
        }
    }

    /// <summary>
    /// Snapshot of persisted history for the settings screen.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the load.</param>
    /// <returns>The persisted messages, oldest first.</returns>
    public async IAsyncEnumerable<ChatMessage> PersistedHistoryAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var store = _historyStore;
        if (store is null)
        {
            yield break;
        }

        var messages = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        foreach (var message in messages)
        {
            yield return message;
        }
    }

    /// <summary>
    /// Load persisted messages into the in-memory request window on startup.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the load.</param>
    /// <returns>A task that completes when the history was restored.</returns>
    public async Task RestoreHistoryAsync(CancellationToken cancellationToken = default)
    {
        var store = _historyStore;
        if (store is null)
        {
            return;
        }

        var saved = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        lock (_historyGate)
        {
            _history = TakeLast(saved, MaxHistoryMessages);
        }
    }

    /// <summary>
    /// Drops the in-memory and the persisted history.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the write.</param>
    /// <returns>A task that completes when the history was cleared.</returns>
    public async Task ClearHistoryAsync(CancellationToken cancellationToken = default)
    {
        lock (_historyGate)
        {
            _history = new List<ChatMessage>();
        }

        var store = _historyStore;
        if (store is not null)
        {
            await store.ClearAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// v1.5.2: one-shot streaming used by the proactive reminder. Unlike
    /// <see cref="SendAsync"/> it never touches the chat history and ignores
    /// memory mode.
    /// </summary>
    /// <param name="config">The endpoint configuration.</param>
    /// <param name="messages">The request messages.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>The text chunks of the answer.</returns>
    public async IAsyncEnumerable<string> StreamOnceAsync(
        ApiConfig config,
        IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // The SSE client applies no read timeout of its own (a reasoning model
        // may stay silent for a long time before its first token), so this
        // entry point needs an overall budget of its own: a server that keeps
        // the connection open but never sends anything would otherwise hang
        // the caller forever.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromMilliseconds(RequestTimeoutMs));

        await foreach (var streamEvent in _client
            .StreamAsync(config, messages, budget.Token)
            .ConfigureAwait(false))
        {
            if (streamEvent is ChatStreamEvent.Delta delta)
            {
                yield return delta.Text;
            }
        }
    }

    /// <summary>
    /// Sends a message and streams the answer.
    /// </summary>
    /// <param name="userText">What the user typed.</param>
    /// <param name="character">The pet that answers.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>The stream of events.</returns>
    public async IAsyncEnumerable<ChatStreamEvent> SendAsync(
        string userText,
        PuppyCharacter character,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var clean = userText.Trim();
        if (clean.Length == 0)
        {
            yield break;
        }

        var config = _settings.ToApiConfig();
        if (!config.IsConfigured)
        {
            yield return new ChatStreamEvent.Error(
                ChatErrorKind.MissingApiKey,
                Message: FriendlyError.For(character, ChatErrorKind.MissingApiKey));
            yield break;
        }

        var systemPrompt = BuildSystemPrompt(character, config);

        // Memory mode off => stateless: only system prompt + current message.
        var memoryOn = _settings.MemoryEnabled;

        // Atomic snapshot: the restore path may be writing concurrently.
        var snapshot = HistorySnapshot();
        var requestMessages = new List<ChatMessage>(snapshot.Count + 2);
        requestMessages.Add(new ChatMessage(ChatRole.System, systemPrompt));
        if (memoryOn)
        {
            requestMessages.AddRange(snapshot);
        }

        requestMessages.Add(new ChatMessage(ChatRole.User, clean));

        var assistantText = new StringBuilder();
        var sawText = false;
        var sawDone = false;
        var hadError = false;

        // The SSE client no longer applies a read timeout, because a
        // reasoning model can stay silent for a long time before its first
        // token. This overall budget keeps a dead connection from hanging the
        // chat forever.
        await foreach (var streamEvent in StreamWithTimeoutAsync(
            config,
            requestMessages,
            character,
            cancellationToken).ConfigureAwait(false))
        {
            switch (streamEvent)
            {
                case ChatStreamEvent.Tag tag:
                    yield return tag;
                    break;

                case ChatStreamEvent.Delta delta:
                    sawText = true;
                    assistantText.Append(delta.Text);
                    yield return delta;
                    break;

                case ChatStreamEvent.Done:
                    sawDone = true;
                    if (sawText)
                    {
                        await CommitAsync(clean, assistantText.ToString(), cancellationToken).ConfigureAwait(false);
                        yield return ChatStreamEvent.Done.Instance;
                    }
                    else
                    {
                        yield return new ChatStreamEvent.Error(
                            ChatErrorKind.EmptyResponse,
                            Message: FriendlyError.For(character, ChatErrorKind.EmptyResponse));
                    }

                    break;

                case ChatStreamEvent.Error error:
                    hadError = true;
                    yield return new ChatStreamEvent.Error(
                        error.Kind,
                        error.Detail,
                        error.Message ?? FriendlyError.For(character, error.Kind, error.Detail));
                    break;
            }
        }

        // Defensive: a proxy may close the stream without a [DONE] sentinel.
        if (!sawDone && sawText && !hadError)
        {
            await CommitAsync(clean, assistantText.ToString(), cancellationToken).ConfigureAwait(false);
            yield return ChatStreamEvent.Done.Instance;
        }
    }

    /// <summary>
    /// Builds the system prompt of a request.
    /// </summary>
    /// <param name="character">The pet that answers.</param>
    /// <param name="config">The configuration holding the custom prompts.</param>
    /// <param name="batteryLevel">The phone battery level in percent.</param>
    /// <param name="time">The current time, formatted as <c>HH:mm</c>.</param>
    /// <returns>The system prompt.</returns>
    public string BuildSystemPrompt(
        PuppyCharacter character,
        ApiConfig? config = null,
        int? batteryLevel = null,
        string? time = null) =>
        SystemPromptBuilder.Build(
            character,
            config ?? new ApiConfig(),
            batteryLevel ?? _batteryLevelProvider(),
            time ?? _timeProvider());

    /// <summary>
    /// Returns the in-character bubble of a failure.
    /// </summary>
    /// <param name="character">The pet that speaks the bubble.</param>
    /// <param name="kind">The failure category.</param>
    /// <param name="detail">The technical detail; it is never shown to the user.</param>
    /// <returns>The bubble text.</returns>
    public string FriendlyErrorFor(PuppyCharacter character, ChatErrorKind kind, string detail = "") =>
        FriendlyError.For(character, kind, detail);

    /// <summary>
    /// The default time provider: <c>HH:mm</c> in the current culture.
    /// </summary>
    private static string DefaultTimeProvider() =>
        DateTime.Now.ToString("HH:mm", CultureInfo.CurrentCulture);

    /// <summary>
    /// Appends a round to the request window and to the persistence.
    /// </summary>
    private async Task CommitAsync(string userText, string assistantText, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(assistantText))
        {
            return;
        }

        var userMessage = new ChatMessage(ChatRole.User, userText);
        var assistantMessage = new ChatMessage(ChatRole.Assistant, assistantText);

        // The update is atomic, so concurrent commits cannot interleave and
        // lose a round.
        lock (_historyGate)
        {
            var updated = new List<ChatMessage>(_history.Count + 2);
            updated.AddRange(_history);
            updated.Add(userMessage);
            updated.Add(assistantMessage);
            _history = TakeLast(updated, MaxHistoryMessages);
        }

        // Persist every round so "chat history" survives an app restart.
        var store = _historyStore;
        if (store is not null)
        {
            await store
                .AppendAllAsync(new[] { userMessage, assistantMessage }, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Keeps the last <paramref name="count"/> messages.
    /// </summary>
    private static List<ChatMessage> TakeLast(IReadOnlyList<ChatMessage> messages, int count)
    {
        if (messages.Count <= count)
        {
            return new List<ChatMessage>(messages);
        }

        var result = new List<ChatMessage>(count);
        for (var index = messages.Count - count; index < messages.Count; index++)
        {
            result.Add(messages[index]);
        }

        return result;
    }

    /// <summary>
    /// Wraps the client stream into the overall request budget.
    /// </summary>
    private IAsyncEnumerable<ChatStreamEvent> StreamWithTimeoutAsync(
        ApiConfig config,
        IReadOnlyList<ChatMessage> messages,
        PuppyCharacter character,
        CancellationToken cancellationToken) =>
        new TimeoutGuard(this, config, messages, character, cancellationToken);

    /// <summary>
    /// Applies the overall request budget to the client stream.
    ///
    /// C# forbids <c>yield return</c> inside a <c>try</c> block that has catch
    /// clauses, so the budget is applied by a hand written enumerator.
    /// </summary>
    private sealed class TimeoutGuard : IAsyncEnumerable<ChatStreamEvent>
    {
        private readonly ChatRepository _repository;
        private readonly ApiConfig _config;
        private readonly IReadOnlyList<ChatMessage> _messages;
        private readonly PuppyCharacter _character;
        private readonly CancellationToken _cancellationToken;

        public TimeoutGuard(
            ChatRepository repository,
            ApiConfig config,
            IReadOnlyList<ChatMessage> messages,
            PuppyCharacter character,
            CancellationToken cancellationToken)
        {
            _repository = repository;
            _config = config;
            _messages = messages;
            _character = character;
            _cancellationToken = cancellationToken;
        }

        public IAsyncEnumerator<ChatStreamEvent> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new Enumerator(this, cancellationToken);

        private sealed class Enumerator : IAsyncEnumerator<ChatStreamEvent>
        {
            private readonly TimeoutGuard _owner;
            private readonly CancellationToken _enumeratorToken;
            private readonly System.Diagnostics.Stopwatch _stopwatch =
                System.Diagnostics.Stopwatch.StartNew();
            private readonly TimeSpan _budget =
                TimeSpan.FromMilliseconds(RequestTimeoutMs);
            private CancellationTokenSource? _cts;
            private IAsyncEnumerator<ChatStreamEvent>? _inner;
            private bool _finished;

            public Enumerator(TimeoutGuard owner, CancellationToken enumeratorToken)
            {
                _owner = owner;
                _enumeratorToken = enumeratorToken;
            }

            public ChatStreamEvent Current { get; private set; } = ChatStreamEvent.Done.Instance;

            public async ValueTask<bool> MoveNextAsync()
            {
                if (_finished)
                {
                    return false;
                }

                _cts ??= CancellationTokenSource.CreateLinkedTokenSource(
                    _owner._cancellationToken,
                    _enumeratorToken);

                // The budget is the *total* time of the request, not the gap
                // between two events. Re-arming the timer on every step would
                // let a server that dribbles out one token every few minutes
                // hold the connection - and the bill - open indefinitely.
                var elapsed = _stopwatch.Elapsed;
                if (elapsed >= _budget)
                {
                    _finished = true;
                    _cts.Cancel();
                    Current = new ChatStreamEvent.Error(
                        ChatErrorKind.Timeout,
                        Message: FriendlyError.For(_owner._character, ChatErrorKind.Timeout));
                    return true;
                }

                _cts.CancelAfter(_budget - elapsed);

                try
                {
                    _inner ??= _owner._repository._client
                        .StreamAsync(_owner._config, _owner._messages, _cts.Token)
                        .GetAsyncEnumerator(_cts.Token);

                    if (await _inner.MoveNextAsync().ConfigureAwait(false))
                    {
                        Current = _inner.Current;
                        return true;
                    }

                    _finished = true;
                    return false;
                }
                catch (OperationCanceledException) when (
                    _cts.IsCancellationRequested &&
                    !_owner._cancellationToken.IsCancellationRequested &&
                    !_enumeratorToken.IsCancellationRequested)
                {
                    // The overall budget expired.
                    _finished = true;
                    Current = new ChatStreamEvent.Error(
                        ChatErrorKind.Timeout,
                        Message: FriendlyError.For(_owner._character, ChatErrorKind.Timeout));
                    return true;
                }            }

            public ValueTask DisposeAsync()
            {
                // Abort the request when the consumer stops early - the
                // connection has to die right away, not after the budget.
                //
                // Cancel() runs the registered callbacks synchronously and
                // throws an AggregateException when one of them fails. That
                // must not escape: the answer has already been streamed at
                // this point, and a throwing cleanup would replace it with a
                // "network error" bubble.
                try
                {
                    _cts?.Cancel();
                }
                catch (Exception)
                {
                    // The cleanup of a callback failed; the request is aborted
                    // all the same.
                }

                _cts?.Dispose();
                var inner = _inner;
                _inner = null;
                _finished = true;
                return inner?.DisposeAsync() ?? default;
            }
        }
    }
}

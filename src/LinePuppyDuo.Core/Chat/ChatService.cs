using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;

namespace LinePuppyDuo.Core.Chat;

/// <summary>
/// Drives one conversation with the model.
/// </summary>
/// <remarks>
/// <para>This is the Windows counterpart of the chat orchestration that lives
/// inside <c>PetOverlayService</c> on Android. It owns:</para>
/// <list type="bullet">
///   <item><description>the streaming request and its cancellation;</description></item>
///   <item><description>the mapping of the LLM's emotion tag onto an animation;</description></item>
///   <item><description>what the bubble shows while the answer streams in.</description></item>
/// </list>
/// <para><b>Cancellation has to be real.</b> The Android v1.5.3 changelog calls
/// this out explicitly: before the fix, "cancel" only stopped the UI while the
/// server kept generating - and kept billing for it. Here the cancellation
/// token is passed straight into the repository, which aborts the HTTP request
/// and closes the socket.</para>
/// </remarks>
public sealed class ChatService : IDisposable
{
    private readonly IChatPresenter _presenter;
    private readonly ChatRepository _repository;
    private CancellationTokenSource? _active;

    /// <summary>Creates the service.</summary>
    /// <param name="presenter">Receives the text and the animation states.</param>
    /// <param name="repository">The repository that talks to the model.</param>
    public ChatService(IChatPresenter presenter, ChatRepository repository)
    {
        _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    /// <summary>True while a request is in flight.</summary>
    public bool IsBusy => _active is not null;

    /// <summary>
    /// Sends a message and streams the answer into the pet's speech bubble.
    /// </summary>
    /// <param name="text">What the user typed.</param>
    /// <param name="character">Who to talk to.</param>
    /// <param name="onState">Receives the status of the request.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The answer that was streamed, or an empty string on failure.</returns>
    public async Task<string> SendAsync(
        string text,
        PuppyCharacter character,
        Action<string>? onState = null,
        CancellationToken cancellationToken = default)
    {
        var clean = text.Trim();
        if (clean.Length == 0)
        {
            return string.Empty;
        }

        // Only one request at a time; a new one cancels the old.
        Cancel();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _active = cts;

        var answer = new System.Text.StringBuilder();
        var failed = false;

        try
        {
            onState?.Invoke("正在思考…");
            _presenter.ShowText("…", streaming: false);

            await foreach (var streamEvent in _repository
                .SendAsync(clean, character, cts.Token)
                .ConfigureAwait(false))
            {
                switch (streamEvent)
                {
                    case ChatStreamEvent.Tag tag:
                        // The model's emotion tag drives the animation.
                        _presenter.PlayState(tag.State);
                        break;

                    case ChatStreamEvent.Delta delta:
                        answer.Append(delta.Text);
                        _presenter.ShowText(answer.ToString(), streaming: true);
                        break;

                    case ChatStreamEvent.Done:
                        _presenter.ShowText(answer.ToString(), streaming: false);
                        onState?.Invoke($"回复完成（{answer.Length} 字）");
                        break;

                    case ChatStreamEvent.Error error:
                        failed = true;
                        var message = error.Message
                            ?? FriendlyError.For(character, error.Kind, error.Detail);
                        _presenter.ShowText(message, streaming: false);
                        onState?.Invoke(message);
                        break;
                }
            }

            if (!failed && answer.Length == 0)
            {
                onState?.Invoke("模型没有说话");
            }
        }
        catch (OperationCanceledException)
        {
            // The user cancelled: the request is really aborted, so the server
            // stops generating and stops charging.
            onState?.Invoke("已取消");
            _presenter.ShowText("那先不聊啦～", streaming: false);
        }
        catch (Exception exception)
        {
            failed = true;
            var message = FriendlyError.For(character, ChatErrorKind.Network, exception.Message);
            _presenter.ShowText(message, streaming: false);
            onState?.Invoke(message);
        }
        finally
        {
            if (ReferenceEquals(_active, cts))
            {
                _active = null;
            }

            cts.Dispose();
        }

        return answer.ToString();
    }

    /// <summary>Cancels the request that is currently running, if any.</summary>
    /// <remarks>
    /// <see cref="CancellationTokenSource.Cancel"/> runs every registered
    /// callback synchronously, and it wraps a failing callback into an
    /// <see cref="AggregateException"/>. The SSE client registers a callback
    /// that releases the HTTP response, so a failure there would escape into
    /// the caller - and the caller is often an <c>async void</c> event
    /// handler, where such an exception ends up as a crash dialog and leaves
    /// the window in a half-disabled state. A failing callback must never
    /// stop the cancellation.
    /// </remarks>
    public void Cancel()
    {
        var active = _active;
        if (active is null)
        {
            return;
        }

        try
        {
            active.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already finished.
        }
        catch (AggregateException)
        {
            // A cancellation callback failed. The request is cancelled all
            // the same; only the cleanup of the callback was incomplete.
        }
        catch (Exception)
        {
            // Same reason: cancelling must not throw.
        }
    }

    public void Dispose() => Cancel();
}

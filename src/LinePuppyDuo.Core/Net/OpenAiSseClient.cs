using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Net;

/// <summary>
/// Minimal OpenAI-compatible streaming client.
///
/// The endpoint is normalized from a base URL, so <c>.../v1</c> and
/// <c>.../v1/</c> both become <c>.../v1/chat/completions</c>.
/// </summary>
/// <remarks>
/// <para>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/network/OpenAiSseClient.kt</c>.
/// </para>
/// <para>
/// The transport changed from OkHttp to <see cref="HttpClient"/>:
/// <list type="bullet">
/// <item><description>
/// <c>call.execute()</c> becomes
/// <c>SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)</c>;
/// the response body is streamed instead of buffered.
/// </description></item>
/// <item><description>
/// <c>source.readUtf8Line()</c> becomes <c>StreamReader.ReadLineAsync(ct)</c>,
/// which already buffers across chunk boundaries.
/// </description></item>
/// <item><description>
/// <c>job.invokeOnCompletion(onCancelling = true) { call.cancel() }</c>
/// becomes a <see cref="CancellationToken"/> registration that disposes the
/// response as soon as the cancellation starts, so the socket is closed right
/// away and the server stops generating (and billing) tokens.
/// </description></item>
/// <item><description>
/// <c>readTimeout(0)</c> (infinite) has no direct .NET counterpart on the
/// read path, so the client implements its own <em>idle</em> timeout, which
/// is a different thing than the overall request budget of the repository.
/// </description></item>
/// <item><description>
/// <c>withTimeout(180s)</c> becomes <c>CancellationTokenSource.CancelAfter</c>
/// in the repository.
/// </description></item>
/// <item><description>
/// <c>retryOnConnectionFailure(true)</c> is the default behaviour of
/// <see cref="HttpClientHandler"/>.
/// </description></item>
/// </list>
/// </para>
/// </remarks>
public sealed class OpenAiSseClient : IChatStreamClient, IDisposable
{
    /// <summary>
    /// The default idle timeout between two SSE lines.
    /// </summary>
    /// <remarks>
    /// The Kotlin original configures <c>readTimeout(0)</c>, i.e. "no read
    /// timeout at all", because a streaming response can stay silent for a
    /// long time while a reasoning model thinks. The port keeps that
    /// behaviour: the idle timeout is infinite unless the caller asks for
    /// something else, and the overall budget is enforced by the caller.
    /// </remarks>
    public static readonly TimeSpan DefaultIdleTimeout = Timeout.InfiniteTimeSpan;

    private readonly HttpClient _client;
    private readonly bool _ownsClient;
    private readonly TimeSpan _idleTimeout;

    /// <summary>
    /// Creates a client with its own <see cref="HttpClient"/>.
    /// </summary>
    public OpenAiSseClient()
        : this(CreateDefaultClient(), ownsClient: true, DefaultIdleTimeout)
    {
    }

    /// <summary>
    /// Creates a client on top of an existing <see cref="HttpClient"/>.
    /// </summary>
    /// <param name="client">The transport to use. It is not disposed by this class.</param>
    public OpenAiSseClient(HttpClient client)
        : this(client, ownsClient: false, DefaultIdleTimeout)
    {
    }

    /// <summary>
    /// Creates a client on top of an existing <see cref="HttpClient"/> with an
    /// explicit idle timeout.
    /// </summary>
    /// <param name="client">The transport to use. It is not disposed by this class.</param>
    /// <param name="idleTimeout">
    /// How long the stream may stay silent before the read is aborted with a
    /// <see cref="ChatErrorKind.Timeout"/> error. Use
    /// <see cref="Timeout.InfiniteTimeSpan"/> to disable it.
    /// </param>
    public OpenAiSseClient(HttpClient client, TimeSpan idleTimeout)
        : this(client, ownsClient: false, idleTimeout)
    {
    }

    private OpenAiSseClient(HttpClient client, bool ownsClient, TimeSpan idleTimeout)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _ownsClient = ownsClient;
        _idleTimeout = idleTimeout;
    }

    /// <summary>
    /// The idle timeout between two SSE lines.
    /// </summary>
    public TimeSpan IdleTimeout => _idleTimeout;

    /// <summary>
    /// Streams the assistant answer.
    /// </summary>
    /// <param name="config">The endpoint configuration.</param>
    /// <param name="messages">The request messages.</param>
    /// <param name="cancellationToken">
    /// Cancelling the token closes the connection immediately.
    /// </param>
    /// <returns>The stream of events.</returns>
    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ApiConfig config,
        IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var enumerator = new SseEnumerator(this, config, messages, cancellationToken);
        try
        {
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                yield return enumerator.Current;
            }
        }
        finally
        {
            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Builds the request body.
    ///
    /// Only the portable subset is sent. Reasoning models and several
    /// OpenAI-compatible proxies reject temperature/max_tokens with a 400,
    /// which used to surface as the generic "server is busy" bubble.
    /// Length is controlled by the system prompt instead.
    /// </summary>
    /// <param name="config">The endpoint configuration.</param>
    /// <param name="messages">The request messages.</param>
    /// <returns>The JSON body.</returns>
    public static string BuildBody(ApiConfig config, IReadOnlyList<ChatMessage> messages)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("model", config.Model);
            writer.WriteBoolean("stream", true);
            writer.WriteStartArray("messages");
            foreach (var message in messages)
            {
                writer.WriteStartObject();
                writer.WriteString("role", message.Role.WireName());
                writer.WriteString("content", message.Content);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>
    /// Maps an HTTP status code to an error kind.
    /// </summary>
    /// <param name="code">The HTTP status code.</param>
    /// <returns>The matching error kind.</returns>
    public static ChatErrorKind KindFor(int code) => code switch
    {
        401 or 403 => ChatErrorKind.Unauthorized,
        429 => ChatErrorKind.RateLimited,
        _ => ChatErrorKind.Http,
    };

    /// <summary>
    /// Releases the owned <see cref="HttpClient"/>.
    /// </summary>
    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }

    /// <summary>
    /// The default transport: a 15 s connect timeout, an infinite read timeout
    /// and a connection pool that recycles connections on the same cadence as
    /// the OkHttp <c>pingInterval(30s)</c>.
    /// </summary>
    private static HttpClient CreateDefaultClient()
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromSeconds(30),
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.None,
        };

        return new HttpClient(handler, disposeHandler: true)
        {
            // readTimeout(0): a streaming response can stay silent for a long
            // time while a reasoning model thinks. A read timeout aborted
            // those replies, so SSE reads use no timeout and the overall
            // budget is enforced by the caller instead.
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    /// <summary>
    /// The HTTP worker.
    ///
    /// C# forbids <c>yield return</c> inside a <c>try</c> block that has catch
    /// clauses, so the request/response handling lives in a hand written
    /// enumerator instead of an iterator method.
    /// </summary>
    private sealed class SseEnumerator : IAsyncEnumerator<ChatStreamEvent>
    {
        private enum Phase
        {
            Setup,
            Streaming,
            Complete,
        }

        private readonly OpenAiSseClient _owner;
        private readonly ApiConfig _config;
        private readonly IReadOnlyList<ChatMessage> _messages;
        private readonly CancellationToken _cancellationToken;
        private readonly Queue<ChatStreamEvent> _pending = new();
        private readonly ResponseHolder _responseHolder = new();

        private Phase _phase = Phase.Setup;
        private bool _finished;
        private bool _sawContent;
        private HttpRequestMessage? _request;
        private HttpResponseMessage? _response;
        private CancellationTokenRegistration _registration;
        private CancellationTokenSource? _idleCts;
        private StreamReader? _reader;
        private TagHeaderBuffer? _parser;

        public SseEnumerator(
            OpenAiSseClient owner,
            ApiConfig config,
            IReadOnlyList<ChatMessage> messages,
            CancellationToken cancellationToken)
        {
            _owner = owner;
            _config = config;
            _messages = messages;
            _cancellationToken = cancellationToken;
        }

        public ChatStreamEvent Current { get; private set; } = ChatStreamEvent.Done.Instance;

        public async ValueTask<bool> MoveNextAsync()
        {
            if (_finished)
            {
                return false;
            }

            if (_pending.Count > 0)
            {
                Current = _pending.Dequeue();
                return true;
            }

            try
            {
                // Keep stepping until the step actually produces an event or
                // the stream ends.
                //
                // A single setup/read step often produces nothing: the setup
                // step only switches the phase to Streaming, and a read step
                // can consume a blank separator line, an "event:"/"id:" line,
                // or a role-only chunk whose delta content is null. Treating
                // "this step produced no event" as "the stream is over" ended
                // the enumeration before a single byte of the body was read.
                while (!_finished && _pending.Count == 0)
                {
                    switch (_phase)
                    {
                        case Phase.Setup:
                            await SetupAsync().ConfigureAwait(false);
                            break;
                        case Phase.Streaming:
                            await ReadStepAsync().ConfigureAwait(false);
                            break;
                        default:
                            _finished = true;
                            break;
                    }
                }
            }
            catch (OperationCanceledException) when (_cancellationToken.IsCancellationRequested)
            {
                // The caller cancelled the request. The Kotlin original
                // rethrows the CancellationException, so the cancellation
                // propagates and the connection is torn down.
                _finished = true;
                throw;
            }
            catch (OperationCanceledException)
            {
                // The idle timeout fired while the stream was silent.
                _finished = true;
                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.Timeout, "Read timed out"));
            }
            catch (HttpRequestException exception) when (_cancellationToken.IsCancellationRequested)
            {
                // The socket was aborted because the caller cancelled.
                _finished = true;
                throw new OperationCanceledException("chat request canceled", exception, _cancellationToken);
            }
            catch (HttpRequestException exception) when (IsTimeout(exception))
            {
                _finished = true;
                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.Timeout, exception.Message));
            }
            catch (HttpRequestException exception)
            {
                _finished = true;
                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.Network, exception.Message));
            }
            catch (IOException exception)
            {
                _finished = true;
                if (_cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException("chat request canceled", exception, _cancellationToken);
                }

                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.Network, exception.Message));
            }
            catch (ObjectDisposedException exception)
            {
                // The response was torn down because the caller cancelled.
                _finished = true;
                if (_cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException("chat request canceled", exception, _cancellationToken);
                }

                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.Network, exception.Message));
            }

            if (_pending.Count == 0)
            {
                _finished = true;
                return false;
            }

            Current = _pending.Dequeue();
            return true;
        }

        public ValueTask DisposeAsync()
        {
            _registration.Dispose();
            _reader?.Dispose();
            _responseHolder.Dispose();
            _request?.Dispose();
            _idleCts?.Dispose();
            _finished = true;
            return default;
        }

        /// <summary>
        /// Validates the configuration and opens the connection.
        /// </summary>
        private async Task SetupAsync()
        {
            if (string.IsNullOrWhiteSpace(_config.ApiKey))
            {
                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.MissingApiKey));
                _phase = Phase.Complete;
                return;
            }

            var endpoint = EndpointResolver.EndpointFor(_config.BaseUrl);
            if (string.IsNullOrWhiteSpace(endpoint))
            {
                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.InvalidUrl));
                _phase = Phase.Complete;
                return;
            }

            // The API key travels in an Authorization header. Over plain HTTP it
            // would be readable by anything on the network path, so only local
            // endpoints (Ollama on the same machine or the LAN) may use http://.
            if (!EndpointResolver.IsTransportAllowed(endpoint))
            {
                _pending.Enqueue(
                    new ChatStreamEvent.Error(
                        ChatErrorKind.InsecureTransport,
                        endpoint,
                        "远程接口必须使用 https://，否则 API Key 会以明文过网。" +
                        "本地 Ollama 可以继续使用 http://127.0.0.1 或局域网地址。"));
                _phase = Phase.Complete;
                return;
            }

            try
            {
                _request = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    // The media type is "application/json; charset=utf-8".
                    Content = new StringContent(
                        BuildBody(_config, _messages),
                        Encoding.UTF8,
                        "application/json"),
                };
            }
            catch (Exception exception) when (
                exception is UriFormatException or InvalidOperationException or ArgumentException)
            {
                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.InvalidUrl, exception.Message));
                _phase = Phase.Complete;
                return;
            }

            // The API key must not contain CR or LF: those characters would
            // end the header line and whatever follows would be parsed as
            // another header. A key pasted with a line break in it would
            // otherwise inject headers into the request.
            if (_config.ApiKey.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            {
                _pending.Enqueue(new ChatStreamEvent.Error(
                    ChatErrorKind.InvalidUrl,
                    "The API key contains a line break and cannot be sent."));
                _phase = Phase.Complete;
                return;
            }

            if (!_request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _config.ApiKey))
            {
                _pending.Enqueue(new ChatStreamEvent.Error(
                    ChatErrorKind.Unauthorized,
                    "The API key could not be put into the request."));
                _phase = Phase.Complete;
                return;
            }

            _request.Headers.TryAddWithoutValidation("Accept", "text/event-stream");

            try
            {
                _response = await _owner._client
                    .SendAsync(_request, HttpCompletionOption.ResponseHeadersRead, _cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (InvalidOperationException exception)
            {
                // e.g. a relative request URI - the Kotlin original throws an
                // IllegalArgumentException while building the request.
                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.InvalidUrl, exception.Message));
                _phase = Phase.Complete;
                return;
            }

            _responseHolder.Set(_response);

            // `onCancelling = true` makes the handler fire the moment
            // cancellation *starts*, not when the request finally completes.
            // The reader is blocked in a synchronous socket read, so it can
            // only unwind after the connection is actually closed - with the
            // default (onCancelling = false) the callback would never run and
            // the server would keep generating (and billing) tokens after the
            // user hit cancel.
            _registration = _cancellationToken.Register(
                static state => ((ResponseHolder)state!).Dispose(),
                _responseHolder);

            // The registration runs immediately when the token was already
            // cancelled; in that case the response is gone.
            _cancellationToken.ThrowIfCancellationRequested();

            if (!_response.IsSuccessStatusCode)
            {
                var detail = await ReadErrorDetailAsync(_response, _cancellationToken).ConfigureAwait(false);
                var code = (int)_response.StatusCode;
                _pending.Enqueue(new ChatStreamEvent.Error(KindFor(code), $"HTTP {code} {detail}"));
                _phase = Phase.Complete;
                return;
            }

            var stream = await _response.Content.ReadAsStreamAsync(_cancellationToken).ConfigureAwait(false);
            _reader = new StreamReader(stream, Encoding.UTF8);
            _parser = new TagHeaderBuffer();
            _phase = Phase.Streaming;
        }

        /// <summary>
        /// Reads and parses one SSE line.
        /// </summary>
        private async Task ReadStepAsync()
        {
            var line = await ReadLineAsync().ConfigureAwait(false);
            if (line is null)
            {
                FinishStream();
                return;
            }

            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                return;
            }

            var payload = line.Substring(5).Trim();
            if (payload.Length == 0)
            {
                return;
            }

            if (payload == "[DONE]")
            {
                FinishStream();
                return;
            }

            using var document = ParseJson(payload);
            if (document is null)
            {
                return;
            }

            var json = document.RootElement;

            if (TryGetProperty(json, "error", out var apiError) && apiError.ValueKind == JsonValueKind.Object)
            {
                _pending.Enqueue(
                    new ChatStreamEvent.Error(
                        ChatErrorKind.Http,
                        OptString(apiError, "message", "server error")));
                _phase = Phase.Complete;
                return;
            }

            if (!TryGetProperty(json, "choices", out var choices) || choices.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            if (choices.GetArrayLength() == 0)
            {
                return;
            }

            var choice = choices[0];
            if (choice.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (!TryGetProperty(choice, "delta", out var delta) || delta.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var content = IsNullProperty(delta, "content")
                ? string.Empty
                : OptString(delta, "content", string.Empty);
            if (content.Length == 0)
            {
                return;
            }

            _sawContent = true;
            var result = _parser!.Feed(content);
            if (result.State is not null)
            {
                _pending.Enqueue(new ChatStreamEvent.Tag(result.State.Value));
            }

            if (result.Text.Length > 0)
            {
                _pending.Enqueue(new ChatStreamEvent.Delta(result.Text));
            }
        }

        /// <summary>
        /// Flushes the tag buffer and reports the end of the stream.
        /// </summary>
        private void FinishStream()
        {
            var tail = _parser!.Finish();
            if (tail.State is not null)
            {
                _pending.Enqueue(new ChatStreamEvent.Tag(tail.State.Value));
            }

            if (tail.Text.Length > 0)
            {
                _pending.Enqueue(new ChatStreamEvent.Delta(tail.Text));
            }

            if (!_sawContent && tail.Text.Length == 0)
            {
                _pending.Enqueue(new ChatStreamEvent.Error(ChatErrorKind.EmptyResponse));
            }
            else
            {
                _pending.Enqueue(ChatStreamEvent.Done.Instance);
            }

            _phase = Phase.Complete;
        }

        /// <summary>
        /// Reads one line and keeps the idle timer in sync.
        /// </summary>
        private async Task<string?> ReadLineAsync()
        {
            if (_owner._idleTimeout == Timeout.InfiniteTimeSpan)
            {
                return await _reader!.ReadLineAsync(_cancellationToken).ConfigureAwait(false);
            }

            _idleCts ??= CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken);
            _idleCts.CancelAfter(_owner._idleTimeout);
            var line = await _reader!.ReadLineAsync(_idleCts.Token).ConfigureAwait(false);

            // The line arrived: stop the idle timer until the next read.
            _idleCts.CancelAfter(Timeout.InfiniteTimeSpan);
            return line;
        }

        /// <summary>
        /// Reads at most 300 characters of the error body.
        /// </summary>
        /// <remarks>
        /// The body is read with a hard limit: an error page can be megabytes
        /// large, and reading it whole would fill the memory (the truncation
        /// happens afterwards, so it does not help). The read also has its own
        /// timeout, because the client-wide timeout is infinite - a server
        /// that sends the headers and then stalls would otherwise hang the
        /// request forever.
        /// </remarks>
        private static async Task<string> ReadErrorDetailAsync(
            HttpResponseMessage response,
            CancellationToken cancellationToken)
        {
            const int limit = 300;

            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));

                await using var stream = await response.Content
                    .ReadAsStreamAsync(timeout.Token)
                    .ConfigureAwait(false);

                var buffer = new byte[limit];
                var read = 0;
                while (read < limit)
                {
                    var count = await stream
                        .ReadAsync(buffer.AsMemory(read, limit - read), timeout.Token)
                        .ConfigureAwait(false);
                    if (count == 0)
                    {
                        break;
                    }

                    read += count;
                }

                return Encoding.UTF8.GetString(buffer, 0, read);
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Parses a payload; <see langword="null"/> when it is not valid JSON.
        /// </summary>
        private static JsonDocument? ParseJson(string payload)
        {
            try
            {
                return JsonDocument.Parse(payload);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                value = default;
                return false;
            }

            return element.TryGetProperty(name, out value);
        }

        /// <summary>
        /// The Kotlin counterpart is <c>JSONObject.optString(name, fallback)</c>.
        /// </summary>
        private static string OptString(JsonElement element, string name, string fallback)
        {
            if (!TryGetProperty(element, name, out var value))
            {
                return fallback;
            }

            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? fallback,
                JsonValueKind.Null => "null",
                JsonValueKind.Undefined => fallback,
                _ => value.GetRawText(),
            };
        }

        /// <summary>
        /// The Kotlin counterpart is <c>JSONObject.isNull(name)</c>, which is
        /// also true when the property is missing.
        /// </summary>
        private static bool IsNullProperty(JsonElement element, string name)
        {
            if (!TryGetProperty(element, name, out var value))
            {
                return true;
            }

            return value.ValueKind == JsonValueKind.Null;
        }

        /// <summary>
        /// Detects a transport timeout.
        /// </summary>
        private static bool IsTimeout(HttpRequestException exception)
        {
            for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException)
            {
                if (inner is TimeoutException)
                {
                    return true;
                }

                if (inner is SocketException socket && socket.SocketErrorCode == SocketError.TimedOut)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Holds the response so that a cancellation can dispose it even when the
    /// cancellation races with the assignment.
    /// </summary>
    private sealed class ResponseHolder
    {
        private readonly object _gate = new();
        private HttpResponseMessage? _response;
        private bool _disposed;

        public void Set(HttpResponseMessage response)
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    response.Dispose();
                    return;
                }

                _response = response;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _response?.Dispose();
                _response = null;
            }
        }
    }
}

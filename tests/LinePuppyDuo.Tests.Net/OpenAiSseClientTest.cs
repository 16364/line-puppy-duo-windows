using System.Net;
using System.Text;

using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;
using Xunit;

namespace LinePuppyDuo.Tests.Net;

/// <summary>
/// Locks the HTTP/SSE behaviour of <see cref="OpenAiSseClient"/> without any
/// real network traffic: the transport is a fake <see cref="HttpMessageHandler"/>.
/// </summary>
/// <remarks>
/// Covers the configuration guards (missing key, invalid URL, plain HTTP
/// transport), the HTTP status to <see cref="ChatErrorKind"/> mapping, the SSE
/// parsing path through <see cref="TagHeaderBuffer"/> and the request body.
/// </remarks>
public class OpenAiSseClientTest
{
    [Fact]
    public async Task missing_api_key_yields_the_error_without_a_request()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("must not be called"));
        using var client = new OpenAiSseClient(new HttpClient(handler));

        var events = await CollectAsync(client, new ApiConfig { ApiKey = string.Empty });

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.MissingApiKey, error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task blank_base_url_is_an_invalid_url()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("must not be called"));
        using var client = new OpenAiSseClient(new HttpClient(handler));

        var events = await CollectAsync(client, new ApiConfig { ApiKey = "k", BaseUrl = "  " });

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.InvalidUrl, error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task remote_plain_http_is_rejected_as_insecure_transport()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("must not be called"));
        using var client = new OpenAiSseClient(new HttpClient(handler));

        var events = await CollectAsync(
            client,
            new ApiConfig { ApiKey = "k", BaseUrl = "http://example.com" });

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.InsecureTransport, error.Kind);
        Assert.Equal("http://example.com/chat/completions", error.Detail);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task private_lan_plain_http_is_allowed_and_the_endpoint_is_normalized()
    {
        var handler = new FakeHandler(_ => SseResponse("data: [DONE]\n\n"));
        using var client = new OpenAiSseClient(new HttpClient(handler));

        await CollectAsync(
            client,
            new ApiConfig { ApiKey = "k", BaseUrl = "http://192.168.1.20:11434" });

        var request = Assert.Single(handler.Requests);
        Assert.Equal("http://192.168.1.20:11434/v1/chat/completions", request.RequestUri!.ToString());
        Assert.Equal("Bearer k", request.Headers.GetValues("Authorization").Single());
        Assert.Equal("text/event-stream", request.Headers.GetValues("Accept").Single());
    }

    // BUG (source): OpenAiSseClient.SseEnumerator.MoveNextAsync (OpenAiSseClient.cs
    // around lines 355-360) marks the enumerator finished whenever SetupAsync
    // left no pending error event. A successful HTTP response therefore
    // terminates the stream before a single body line is read: no Tag, no
    // Delta and no Done is ever emitted. Kept as a skipped contract test until
    // the source is fixed; see the report.
    [Fact]
    public async Task a_tag_split_across_sse_chunks_becomes_one_tag_and_one_delta()
    {
        const string body =
            "data: {\"choices\":[{\"delta\":{\"content\":\"[\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"SIG\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"NATURE\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"]\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"汪呜！\"}}]}\n\n" +
            "data: [DONE]\n\n";
        var handler = new FakeHandler(_ => SseResponse(body));
        using var client = new OpenAiSseClient(new HttpClient(handler));

        var events = await CollectAsync(client, Configured());

        Assert.Equal(3, events.Count);
        Assert.Equal(new ChatStreamEvent.Tag(PuppyState.Signature), events[0]);
        Assert.Equal(new ChatStreamEvent.Delta("汪呜！"), events[1]);
        Assert.IsType<ChatStreamEvent.Done>(events[2]);
    }

    [Fact]
    public async Task an_unclosed_short_tag_is_flushed_as_talking_text_at_the_end()
    {
        const string body =
            "data: {\"choices\":[{\"delta\":{\"content\":\"[HAPPY\"}}]}\n\n" +
            "data: [DONE]\n\n";
        var handler = new FakeHandler(_ => SseResponse(body));
        using var client = new OpenAiSseClient(new HttpClient(handler));

        var events = await CollectAsync(client, Configured());

        Assert.Equal(3, events.Count);
        Assert.Equal(new ChatStreamEvent.Tag(PuppyState.Talking), events[0]);
        Assert.Equal(new ChatStreamEvent.Delta("[HAPPY"), events[1]);
        Assert.IsType<ChatStreamEvent.Done>(events[2]);
    }

    [Fact]
    public async Task an_empty_stream_reports_an_empty_response()
    {
        var handler = new FakeHandler(_ => SseResponse(string.Empty));
        using var client = new OpenAiSseClient(new HttpClient(handler));

        var events = await CollectAsync(client, Configured());

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.EmptyResponse, error.Kind);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ChatErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, ChatErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests, ChatErrorKind.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, ChatErrorKind.Http)]
    public async Task http_status_codes_map_to_error_kinds(HttpStatusCode status, ChatErrorKind expected)
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent("server says no", Encoding.UTF8, "text/plain"),
        });
        using var client = new OpenAiSseClient(new HttpClient(handler));

        var events = await CollectAsync(client, Configured());

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(expected, error.Kind);
        Assert.Contains($"HTTP {(int)status}", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task an_error_object_inside_the_stream_maps_to_http()
    {
        const string body = "data: {\"error\":{\"message\":\"quota exceeded\"}}\n\n";
        var handler = new FakeHandler(_ => SseResponse(body));
        using var client = new OpenAiSseClient(new HttpClient(handler));

        var events = await CollectAsync(client, Configured());

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.Http, error.Kind);
        Assert.Equal("quota exceeded", error.Detail);
    }

    [Fact]
    public void kind_for_maps_authentication_rate_limit_and_everything_else()
    {
        Assert.Equal(ChatErrorKind.Unauthorized, OpenAiSseClient.KindFor(401));
        Assert.Equal(ChatErrorKind.Unauthorized, OpenAiSseClient.KindFor(403));
        Assert.Equal(ChatErrorKind.RateLimited, OpenAiSseClient.KindFor(429));
        Assert.Equal(ChatErrorKind.Http, OpenAiSseClient.KindFor(400));
        Assert.Equal(ChatErrorKind.Http, OpenAiSseClient.KindFor(500));
    }

    [Fact]
    public void build_body_sends_only_the_portable_subset()
    {
        var config = new ApiConfig { Model = "gpt-4o-mini", ApiKey = "k", Temperature = 0.2, MaxTokens = 99 };
        var messages = new[]
        {
            new ChatMessage(ChatRole.System, "系统"),
            new ChatMessage(ChatRole.User, "你好"),
        };

        var body = OpenAiSseClient.BuildBody(config, messages);

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal("gpt-4o-mini", root.GetProperty("model").GetString());
        Assert.True(root.GetProperty("stream").GetBoolean());
        var sent = root.GetProperty("messages");
        Assert.Equal(2, sent.GetArrayLength());
        Assert.Equal("system", sent[0].GetProperty("role").GetString());
        Assert.Equal("系统", sent[0].GetProperty("content").GetString());
        Assert.Equal("user", sent[1].GetProperty("role").GetString());

        // Reasoning models / proxies reject these, so they are not sent.
        Assert.False(root.TryGetProperty("temperature", out _));
        Assert.False(root.TryGetProperty("max_tokens", out _));
    }

    private static ApiConfig Configured() => new()
    {
        ApiKey = "test-key",
        BaseUrl = "https://api.openai.com/v1",
    };

    private static async Task<List<ChatStreamEvent>> CollectAsync(OpenAiSseClient client, ApiConfig config)
    {
        var events = new List<ChatStreamEvent>();
        await foreach (var streamEvent in client.StreamAsync(config, Array.Empty<ChatMessage>()))
        {
            events.Add(streamEvent);
        }

        return events;
    }

    private static HttpResponseMessage SseResponse(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "text/event-stream"),
    };

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

        public List<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_handler(request));
        }
    }
}

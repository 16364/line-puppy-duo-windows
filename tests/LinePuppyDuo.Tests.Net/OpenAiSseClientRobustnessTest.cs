using System.Net;
using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;
using Xunit;

namespace LinePuppyDuo.Tests.Net;

/// <summary>
/// Guards the parts of the streaming client that only misbehave when the
/// response body is unusual.
/// </summary>
/// <remarks>
/// <para>These cases exist because of real bugs:</para>
/// <list type="bullet">
/// <item><description>
/// The enumerator used to stop right after the handshake, so a successful
/// response produced no events at all and the chat never showed anything.
/// </description></item>
/// <item><description>
/// The error body was read whole, so a multi-megabyte error page filled the
/// memory.
/// </description></item>
/// <item><description>
/// An API key containing a line break was written into the request header
/// verbatim, which injected a header.
/// </description></item>
/// </list>
/// </remarks>
public class OpenAiSseClientRobustnessTest
{
    /// <summary>
    /// A handler that answers with a fixed status and body.
    /// </summary>
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        private readonly string _contentType;

        public StubHandler(HttpStatusCode status, string body, string contentType = "text/plain")
        {
            _status = status;
            _body = body;
            _contentType = contentType;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;

            var response = new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, System.Text.Encoding.UTF8, _contentType),
            };

            return Task.FromResult(response);
        }
    }

    private static OpenAiSseClient BuildClient(StubHandler handler) =>
        new(new HttpClient(handler));

    private static ApiConfig Config(string apiKey = "sk-test") => new()
    {
        BaseUrl = "https://api.openai.com/v1",
        ApiKey = apiKey,
        Model = "gpt-4o-mini",
    };

    [Fact]
    public async Task a_successful_response_produces_the_events_in_the_body()
    {
        // The body is what the OpenAI compatible API sends: a role chunk, a
        // content chunk and the terminator.
        const string body =
            "data: {\"choices\":[{\"delta\":{\"role\":\"assistant\"}}]}\n\n"
            + "data: {\"choices\":[{\"delta\":{\"content\":\"汪呜\"}}]}\n\n"
            + "data: [DONE]\n\n";

        var handler = new StubHandler(HttpStatusCode.OK, body, "text/event-stream");
        using var client = BuildClient(handler);

        var events = new List<ChatStreamEvent>();
        await foreach (var streamEvent in client
            .StreamAsync(Config(), new[] { new ChatMessage(ChatRole.User, "hi") })
            .ConfigureAwait(false))
        {
            events.Add(streamEvent);
        }

        // The handshake alone must not end the stream - this is the bug the
        // case was written for.
        Assert.Contains(events, e => e is ChatStreamEvent.Delta);
        Assert.Contains(events, e => e is ChatStreamEvent.Done);
    }

    [Fact]
    public async Task a_blank_separator_line_does_not_end_the_stream()
    {
        // A separator line, a comment line and an "event:" line all produce
        // no event - the reader has to keep going.
        const string body =
            "event: message\n"
            + ": a comment\n"
            + "\n"
            + "data: {\"choices\":[{\"delta\":{\"content\":\"汪\"}}]}\n\n"
            + "data: [DONE]\n\n";

        var handler = new StubHandler(HttpStatusCode.OK, body, "text/event-stream");
        using var client = BuildClient(handler);

        var events = new List<ChatStreamEvent>();
        await foreach (var streamEvent in client
            .StreamAsync(Config(), new[] { new ChatMessage(ChatRole.User, "hi") })
            .ConfigureAwait(false))
        {
            events.Add(streamEvent);
        }

        Assert.Contains(events, e => e is ChatStreamEvent.Delta);
    }

    [Fact]
    public async Task a_missing_done_marker_still_delivers_the_text()
    {
        const string body = "data: {\"choices\":[{\"delta\":{\"content\":\"汪呜\"}}]}\n\n";

        var handler = new StubHandler(HttpStatusCode.OK, body, "text/event-stream");
        using var client = BuildClient(handler);

        var events = new List<ChatStreamEvent>();
        await foreach (var streamEvent in client
            .StreamAsync(Config(), new[] { new ChatMessage(ChatRole.User, "hi") })
            .ConfigureAwait(false))
        {
            events.Add(streamEvent);
        }

        Assert.Contains(events, e => e is ChatStreamEvent.Delta);
    }

    [Fact]
    public async Task an_error_status_produces_an_error_event_with_the_status()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized, "no key");
        using var client = BuildClient(handler);

        var events = new List<ChatStreamEvent>();
        await foreach (var streamEvent in client
            .StreamAsync(Config(), new[] { new ChatMessage(ChatRole.User, "hi") })
            .ConfigureAwait(false))
        {
            events.Add(streamEvent);
        }

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.Unauthorized, error.Kind);
        Assert.Contains("401", error.Detail, System.StringComparison.Ordinal);
    }

    [Fact]
    public async Task a_huge_error_body_does_not_fill_the_memory()
    {
        // A megabyte of "error page". The reader stops after 300 characters.
        var handler = new StubHandler(HttpStatusCode.InternalServerError, new string('x', 1_000_000));
        using var client = BuildClient(handler);

        var events = new List<ChatStreamEvent>();
        await foreach (var streamEvent in client
            .StreamAsync(Config(), new[] { new ChatMessage(ChatRole.User, "hi") })
            .ConfigureAwait(false))
        {
            events.Add(streamEvent);
        }

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.Http, error.Kind);

        // The detail is truncated, not the whole page.
        Assert.True(error.Detail.Length <= 400, $"the detail was {error.Detail.Length} characters");
    }

    [Fact]
    public async Task an_api_key_with_a_line_break_is_refused()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "data: [DONE]\n\n");
        using var client = BuildClient(handler);

        var events = new List<ChatStreamEvent>();
        await foreach (var streamEvent in client
            .StreamAsync(
                Config("sk-test\r\nX-Injected: 1"),
                new[] { new ChatMessage(ChatRole.User, "hi") })
            .ConfigureAwait(false))
        {
            events.Add(streamEvent);
        }

        Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Null(handler.LastRequest);
    }
}

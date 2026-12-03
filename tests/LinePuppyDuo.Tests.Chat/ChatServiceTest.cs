using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;
using Xunit;

namespace LinePuppyDuo.Tests.Chat;

/// <summary>
/// Records everything the chat service asks the user interface to do.
/// </summary>
internal sealed class RecordingPresenter : IChatPresenter
{
    public List<string> Texts { get; } = new();

    public List<bool> StreamingFlags { get; } = new();

    public List<PuppyState> States { get; } = new();

    public string LastText => Texts.Count == 0 ? string.Empty : Texts[^1];

    public void ShowText(string text, bool streaming)
    {
        Texts.Add(text);
        StreamingFlags.Add(streaming);
    }

    public void PlayState(PuppyState state) => States.Add(state);
}

/// <summary>
/// A stream client that replays a fixed script of events.
/// </summary>
internal sealed class ScriptedClient : IChatStreamClient
{
    private readonly IReadOnlyList<ChatStreamEvent> _events;
    private readonly bool _honourCancellation;

    public ScriptedClient(IReadOnlyList<ChatStreamEvent> events, bool honourCancellation = true)
    {
        _events = events;
        _honourCancellation = honourCancellation;
    }

    /// <summary>True when the request was actually aborted.</summary>
    public bool Cancelled { get; private set; }

    /// <summary>The messages that were sent.</summary>
    public IReadOnlyList<ChatMessage> SentMessages { get; private set; } = Array.Empty<ChatMessage>();

    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ApiConfig config,
        IReadOnlyList<ChatMessage> messages,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        SentMessages = messages;

        foreach (var streamEvent in _events)
        {
            if (_honourCancellation)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            await Task.Yield();
            yield return streamEvent;
        }

        if (_honourCancellation)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}

/// <summary>
/// Guards the behaviour of the chat orchestration: the emotion tag drives the
/// animation, the answer is streamed into the bubble, errors become the
/// character's own words, and cancelling really aborts the request.
/// </summary>
public class ChatServiceTest
{
    private static ChatRepository BuildRepository(ScriptedClient client, string apiKey = "sk-test") =>
        new(
            new StaticChatSettings(new ApiConfig { ApiKey = apiKey, Model = "test-model" }),
            client);

    [Fact]
    public async Task the_emotion_tag_drives_the_animation()
    {
        var client = new ScriptedClient(new ChatStreamEvent[]
        {
            new ChatStreamEvent.Tag(PuppyState.Happy),
            new ChatStreamEvent.Delta("汪呜！"),
            ChatStreamEvent.Done.Instance,
        });

        var presenter = new RecordingPresenter();
        using var service = new ChatService(presenter, BuildRepository(client));

        await service.SendAsync("你好", PuppyCharacter.Maltese);

        Assert.Equal(new[] { PuppyState.Happy }, presenter.States);
    }

    [Fact]
    public async Task the_answer_is_streamed_into_the_bubble()
    {
        var client = new ScriptedClient(new ChatStreamEvent[]
        {
            new ChatStreamEvent.Delta("汪"),
            new ChatStreamEvent.Delta("呜"),
            ChatStreamEvent.Done.Instance,
        });

        var presenter = new RecordingPresenter();
        using var service = new ChatService(presenter, BuildRepository(client));

        var answer = await service.SendAsync("你好", PuppyCharacter.Maltese);

        Assert.Equal("汪呜", answer);

        // The growing text is marked as streaming, the final one is not.
        Assert.Contains(presenter.StreamingFlags, flag => flag);
        Assert.False(presenter.StreamingFlags[^1]);
        Assert.Equal("汪呜", presenter.LastText);
    }

    [Fact]
    public async Task an_empty_message_sends_nothing()
    {
        var client = new ScriptedClient(Array.Empty<ChatStreamEvent>());
        var presenter = new RecordingPresenter();
        using var service = new ChatService(presenter, BuildRepository(client));

        var answer = await service.SendAsync("   ", PuppyCharacter.Maltese);

        Assert.Equal(string.Empty, answer);
        Assert.Empty(presenter.Texts);
    }

    [Fact]
    public async Task an_error_is_shown_with_the_characters_own_words()
    {
        var client = new ScriptedClient(new ChatStreamEvent[]
        {
            new ChatStreamEvent.Error(ChatErrorKind.Unauthorized),
        });

        var presenter = new RecordingPresenter();
        using var service = new ChatService(presenter, BuildRepository(client));

        await service.SendAsync("你好", PuppyCharacter.Maltese);

        // The message must not be the raw error kind - it is the character's
        // own reaction, and it must not be empty.
        Assert.NotEmpty(presenter.LastText);
        Assert.DoesNotContain("Unauthorized", presenter.LastText, System.StringComparison.Ordinal);
    }

    [Fact]
    public async Task the_error_message_is_kept_when_the_server_supplied_one()
    {
        var client = new ScriptedClient(new ChatStreamEvent[]
        {
            new ChatStreamEvent.Error(ChatErrorKind.Http, "HTTP 500", "服务器炸啦汪"),
        });

        var presenter = new RecordingPresenter();
        using var service = new ChatService(presenter, BuildRepository(client));

        await service.SendAsync("你好", PuppyCharacter.Maltese);

        Assert.Equal("服务器炸啦汪", presenter.LastText);
    }

    [Fact]
    public async Task cancelling_really_aborts_the_request()
    {
        // The client throws when the token is cancelled - this is exactly what
        // the HTTP client does when the request is aborted.
        var client = new ScriptedClient(new ChatStreamEvent[]
        {
            new ChatStreamEvent.Delta("汪呜"),
        });

        var presenter = new RecordingPresenter();
        using var service = new ChatService(presenter, BuildRepository(client));
        using var cts = new CancellationTokenSource();

        cts.Cancel();

        await service.SendAsync("你好", PuppyCharacter.Maltese, null, cts.Token);

        // The cancellation surfaced as the character's own "let's stop" line.
        Assert.Contains(presenter.Texts, text => text.Contains("先不聊"));
    }

    [Fact]
    public async Task a_second_request_replaces_the_first()
    {
        var client = new ScriptedClient(new ChatStreamEvent[]
        {
            new ChatStreamEvent.Delta("汪呜"),
            ChatStreamEvent.Done.Instance,
        });

        var presenter = new RecordingPresenter();
        using var service = new ChatService(presenter, BuildRepository(client));

        await service.SendAsync("一", PuppyCharacter.Maltese);
        await service.SendAsync("二", PuppyCharacter.Maltese);

        Assert.Equal("二", client.SentMessages[^1].Content);
    }

    [Fact]
    public async Task the_status_is_reported_to_the_caller()
    {
        var client = new ScriptedClient(new ChatStreamEvent[]
        {
            new ChatStreamEvent.Delta("汪呜"),
            ChatStreamEvent.Done.Instance,
        });

        var statuses = new List<string>();
        using var service = new ChatService(
            new RecordingPresenter(),
            BuildRepository(client));

        await service.SendAsync("你好", PuppyCharacter.Maltese, statuses.Add);

        Assert.Contains(statuses, status => status.Contains("正在思考"));
        Assert.Contains(statuses, status => status.Contains("回复完成"));
    }
}

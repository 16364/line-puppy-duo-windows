using System.Runtime.CompilerServices;

using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;
using Xunit;

namespace LinePuppyDuo.Tests.Net;

/// <summary>
/// Locks the chat orchestration of <see cref="ChatRepository"/>: the persona
/// prompts, the twelve message request window, the memory switch and the
/// in-character error mapping.
/// </summary>
/// <remarks>
/// The first four cases are ported 1:1 from
/// <c>app/src/test/java/com/linepuppy/app/data/repository/ChatRepositoryTest.kt</c>;
/// the remaining cases pin the request window and the memory mode with a fake
/// <see cref="IChatStreamClient"/> so no network is involved.
/// </remarks>
public class ChatRepositoryTest
{
    [Fact]
    public void maltese_prompt_contains_persona_device_context_and_allowed_tags()
    {
        var repository = NewRepository();

        var prompt = repository.BuildSystemPrompt(PuppyCharacter.Maltese);

        Assert.Contains("马尔济斯", prompt, StringComparison.Ordinal);
        Assert.Contains("21:32", prompt, StringComparison.Ordinal);
        Assert.Contains("76%", prompt, StringComparison.Ordinal);
        Assert.Contains("[SIGNATURE]", prompt, StringComparison.Ordinal);
        Assert.Contains("15~45", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void golden_prompt_uses_its_own_voice()
    {
        var repository = NewRepository();

        var prompt = repository.BuildSystemPrompt(PuppyCharacter.GoldenRetriever);

        Assert.Contains("暖黄色小金毛", prompt, StringComparison.Ordinal);
        Assert.Contains("大暖男", prompt, StringComparison.Ordinal);
        Assert.Contains("嘿嘿", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void custom_persona_overrides_the_default_but_keeps_rules()
    {
        var repository = NewRepository();

        var prompt = repository.BuildSystemPrompt(
            PuppyCharacter.Maltese,
            new ApiConfig { MalteseSystemPrompt = "你是一只测试小狗。" });

        Assert.Contains("你是一只测试小狗。", prompt, StringComparison.Ordinal);
        Assert.Contains("[HAPPY]", prompt, StringComparison.Ordinal);
        Assert.Contains("15~45", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void errors_are_friendly_and_character_specific()
    {
        var repository = NewRepository();

        var maltese = repository.FriendlyErrorFor(PuppyCharacter.Maltese, ChatErrorKind.Network);
        var golden = repository.FriendlyErrorFor(PuppyCharacter.GoldenRetriever, ChatErrorKind.Network);

        Assert.Contains("汪呜", maltese, StringComparison.Ordinal);
        Assert.Contains("信号", golden, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(maltese));
        Assert.False(string.IsNullOrWhiteSpace(golden));
        Assert.NotEqual(maltese, golden);
    }

    [Fact]
    public void the_history_window_is_capped_at_twelve_messages()
    {
        Assert.Equal(12, ChatRepository.MaxHistoryMessages);

        var client = new RecordingChatClient(new ChatStreamEvent.Delta("回"), ChatStreamEvent.Done.Instance);
        var repository = NewRepository(client: client);

        for (var round = 1; round <= 8; round++)
        {
            Consume(repository, $"第{round}轮");
        }

        var history = repository.HistorySnapshot();

        // 8 rounds = 16 messages, trimmed to the last 12 = rounds 3..8.
        Assert.Equal(ChatRepository.MaxHistoryMessages, history.Count);
        Assert.Equal(new ChatMessage(ChatRole.User, "第3轮"), history[0]);
        Assert.Equal(new ChatMessage(ChatRole.Assistant, "回"), history[1]);
        Assert.Equal(new ChatMessage(ChatRole.User, "第8轮"), history[10]);
        Assert.Equal(new ChatMessage(ChatRole.Assistant, "回"), history[11]);
    }

    [Fact]
    public void memory_disabled_sends_only_the_system_prompt_and_the_current_user_message()
    {
        var settings = new MutableChatSettings(Configured(), memoryEnabled: true);
        var client = new RecordingChatClient(new ChatStreamEvent.Delta("回"), ChatStreamEvent.Done.Instance);
        var repository = NewRepository(settings, client);

        // Seed one round of history while memory mode is on.
        Consume(repository, "第一轮");

        settings.MemoryEnabled = false;
        Consume(repository, "第二轮");

        Assert.Equal(2, client.Requests.Count);
        var request = client.Requests[1];
        Assert.Equal(2, request.Count);
        Assert.Equal(ChatRole.System, request[0].Role);
        Assert.Equal(ChatRole.User, request[1].Role);
        Assert.Equal("第二轮", request[1].Content);
    }

    [Fact]
    public void memory_enabled_sends_the_previous_rounds_before_the_current_message()
    {
        var client = new RecordingChatClient(new ChatStreamEvent.Delta("回"), ChatStreamEvent.Done.Instance);
        var repository = NewRepository(client: client);

        Consume(repository, "第一轮");
        Consume(repository, "第二轮");

        Assert.Equal(2, client.Requests.Count);
        var request = client.Requests[1];
        Assert.Equal(4, request.Count);
        Assert.Equal(ChatRole.System, request[0].Role);
        Assert.Equal(new ChatMessage(ChatRole.User, "第一轮"), request[1]);
        Assert.Equal(new ChatMessage(ChatRole.Assistant, "回"), request[2]);
        Assert.Equal(new ChatMessage(ChatRole.User, "第二轮"), request[3]);
    }

    [Fact]
    public void a_missing_api_key_yields_the_friendly_error_without_contacting_the_client()
    {
        var client = new RecordingChatClient(new ChatStreamEvent.Delta("回"), ChatStreamEvent.Done.Instance);
        var settings = new MutableChatSettings(new ApiConfig { ApiKey = string.Empty }, memoryEnabled: true);
        var repository = NewRepository(settings, client);

        var events = Collect(repository, "你好");

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.MissingApiKey, error.Kind);
        Assert.Equal(
            repository.FriendlyErrorFor(PuppyCharacter.Maltese, ChatErrorKind.MissingApiKey),
            error.Message);
        Assert.Empty(client.Requests);
    }

    [Fact]
    public void blank_user_text_is_ignored()
    {
        var client = new RecordingChatClient(new ChatStreamEvent.Delta("回"), ChatStreamEvent.Done.Instance);
        var repository = NewRepository(client: client);

        Assert.Empty(Collect(repository, "   "));
        Assert.Empty(client.Requests);
        Assert.Empty(repository.HistorySnapshot());
    }

    [Fact]
    public void a_stream_without_text_reports_an_empty_response_and_commits_nothing()
    {
        var client = new RecordingChatClient(ChatStreamEvent.Done.Instance);
        var repository = NewRepository(client: client);

        var events = Collect(repository, "你好");

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.EmptyResponse, error.Kind);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
        Assert.Empty(repository.HistorySnapshot());
    }

    [Fact]
    public void a_client_error_keeps_its_kind_and_detail_and_gets_a_friendly_bubble()
    {
        var client = new RecordingChatClient(
            new ChatStreamEvent.Error(ChatErrorKind.Http, "HTTP 500 boom"));
        var repository = NewRepository(client: client);

        var events = Collect(repository, "你好");

        var error = Assert.IsType<ChatStreamEvent.Error>(Assert.Single(events));
        Assert.Equal(ChatErrorKind.Http, error.Kind);
        Assert.Equal("HTTP 500 boom", error.Detail);
        Assert.Equal(
            repository.FriendlyErrorFor(PuppyCharacter.Maltese, ChatErrorKind.Http),
            error.Message);
        Assert.Empty(repository.HistorySnapshot());
    }

    private static ChatRepository NewRepository(
        IChatSettings? settings = null,
        IChatStreamClient? client = null) =>
        new(
            settings ?? new MutableChatSettings(Configured(), memoryEnabled: true),
            client ?? new RecordingChatClient(new ChatStreamEvent.Delta("回"), ChatStreamEvent.Done.Instance),
            batteryLevelProvider: () => 76,
            timeProvider: () => "21:32");

    private static ApiConfig Configured() => new() { ApiKey = "test-key" };

    private static async Task<List<ChatStreamEvent>> CollectAsync(ChatRepository repository, string text)
    {
        var events = new List<ChatStreamEvent>();
        await foreach (var streamEvent in repository.SendAsync(text, PuppyCharacter.Maltese))
        {
            events.Add(streamEvent);
        }

        return events;
    }

    /// <summary>Synchronous helper: the fake stream never actually blocks.</summary>
    private static List<ChatStreamEvent> Collect(ChatRepository repository, string text) =>
        CollectAsync(repository, text).GetAwaiter().GetResult();

    /// <summary>Synchronous helper: the fake stream never actually blocks.</summary>
    private static void Consume(ChatRepository repository, string text) =>
        CollectAsync(repository, text).GetAwaiter().GetResult();

    private sealed class MutableChatSettings : IChatSettings
    {
        public MutableChatSettings(ApiConfig config, bool memoryEnabled)
        {
            Config = config;
            MemoryEnabled = memoryEnabled;
        }

        public ApiConfig Config { get; }

        public bool MemoryEnabled { get; set; }

        public ApiConfig ToApiConfig() => Config;
    }

    private sealed class RecordingChatClient : IChatStreamClient
    {
        private readonly IReadOnlyList<ChatStreamEvent> _events;

        public RecordingChatClient(params ChatStreamEvent[] events) => _events = events;

        public List<IReadOnlyList<ChatMessage>> Requests { get; } = new();

        public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
            ApiConfig config,
            IReadOnlyList<ChatMessage> messages,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(messages.ToArray());
            foreach (var streamEvent in _events)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return streamEvent;
            }

            await Task.CompletedTask;
        }
    }
}

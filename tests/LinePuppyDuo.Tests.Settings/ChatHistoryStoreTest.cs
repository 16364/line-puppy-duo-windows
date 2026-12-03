using System.IO;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Settings;
using Xunit;

namespace LinePuppyDuo.Tests.Settings;

/// <summary>
/// v1.5.2: guards the pure persistence codec (no Android dependencies).
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/test/java/com/linepuppy/app/data/ChatHistoryStoreTest.kt</c>.
/// The names of the three original test cases are kept unchanged; a Kotlin
/// backtick name only loses its spaces, because a C# method name cannot
/// contain them.
/// </remarks>
public class ChatHistoryStoreTest
{
    [Fact]
    public void round_trip_preserves_roles_and_content()
    {
        var messages = new[]
        {
            new ChatMessage(ChatRole.User, "主人你好"),
            new ChatMessage(ChatRole.Assistant, "[HAPPY] 汪呜！今天也要开心♡"),
        };

        Assert.Equal(messages, HistoryCodec.Decode(HistoryCodec.Encode(messages)));
    }

    [Fact]
    public void delimiters_inside_content_survive_round_trip()
    {
        var tricky = "a\u0001b\u0003c\u0002d";
        var messages = new[] { new ChatMessage(ChatRole.Assistant, tricky) };

        var decoded = HistoryCodec.Decode(HistoryCodec.Encode(messages));

        Assert.Equal(tricky, decoded[0].Content);
    }

    [Fact]
    public void empty_and_malformed_input_are_safe()
    {
        Assert.Empty(HistoryCodec.Decode(string.Empty));
        Assert.Empty(HistoryCodec.Decode("garbage"));
    }

    [Fact]
    public void a_record_with_an_unknown_role_is_dropped()
    {
        var raw = "user\u0003hello\u0001wizard\u0003hi\u0001assistant\u0003bye";

        var decoded = HistoryCodec.Decode(raw);

        Assert.Equal(2, decoded.Count);
        Assert.Equal(ChatRole.User, decoded[0].Role);
        Assert.Equal("hello", decoded[0].Content);
        Assert.Equal(ChatRole.Assistant, decoded[1].Role);
        Assert.Equal("bye", decoded[1].Content);
    }

    [Fact]
    public void the_escape_characters_of_the_format_are_escaped_and_restored()
    {
        var messages = new[]
        {
            new ChatMessage(ChatRole.System, "\u0001"),
            new ChatMessage(ChatRole.User, "\u0003"),
            new ChatMessage(ChatRole.Assistant, "\u0002"),
        };

        var decoded = HistoryCodec.Decode(HistoryCodec.Encode(messages));

        Assert.Equal(messages, decoded);
    }

    [Fact]
    public void an_unknown_escape_sequence_keeps_the_following_character()
    {
        // ESC 'x' is not a known escape: the escape character is dropped and
        // the 'x' is kept - the behaviour of the Kotlin original.
        var decoded = HistoryCodec.Decode("user\u0003a\u0002xb");

        Assert.Equal("axb", Assert.Single(decoded).Content);
    }

    [Fact]
    public void the_store_keeps_the_history_across_instances()
    {
        using var directory = new TempDirectory();
        var path = directory.File("chat_history.txt");

        var store = new ChatHistoryStore(path);
        store.Append(ChatRole.User, "主人你好");
        store.Append(ChatRole.Assistant, "[HAPPY] 汪呜！");

        var reopened = new ChatHistoryStore(path);

        Assert.Equal(2, reopened.Load().Count);
        Assert.Equal("主人你好", reopened.Load()[0].Content);
    }

    [Fact]
    public void the_store_ignores_a_blank_message()
    {
        using var directory = new TempDirectory();
        var store = new ChatHistoryStore(directory.File("chat_history.txt"));

        store.Append(ChatRole.User, "   ");
        store.Append(ChatRole.User, string.Empty);

        Assert.Empty(store.Load());
    }

    [Fact]
    public void the_store_keeps_the_newest_120_messages()
    {
        using var directory = new TempDirectory();
        var store = new ChatHistoryStore(directory.File("chat_history.txt"));

        for (var i = 0; i < 130; i++)
        {
            store.Append(ChatRole.User, "message " + i);
        }

        var history = store.Load();

        Assert.Equal(120, history.Count);
        Assert.Equal("message 10", history[0].Content);
        Assert.Equal("message 129", history[119].Content);
    }

    [Fact]
    public void the_store_can_be_cleared()
    {
        using var directory = new TempDirectory();
        var store = new ChatHistoryStore(directory.File("chat_history.txt"));
        store.Append(ChatRole.User, "主人你好");

        store.Clear();

        Assert.Empty(store.Load());
    }

    [Fact]
    public void a_corrupted_history_file_is_treated_like_an_empty_one()
    {
        using var directory = new TempDirectory();
        var path = directory.File("chat_history.txt");
        File.WriteAllText(path, "}not a history{");

        var store = new ChatHistoryStore(path);

        Assert.Empty(store.Load());
    }
}

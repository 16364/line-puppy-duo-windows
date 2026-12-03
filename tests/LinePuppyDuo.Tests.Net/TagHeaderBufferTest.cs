using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;
using Xunit;

namespace LinePuppyDuo.Tests.Net;

/// <summary>
/// Locks the split-tag state machine of <see cref="TagHeaderBuffer"/>.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/test/java/com/linepuppy/app/data/network/OpenAiSseClientTest.kt</c>
/// (the seven <c>TagHeaderBuffer</c> cases); every Kotlin test case has exactly
/// one counterpart here with the same name.
/// </remarks>
public class TagHeaderBufferTest
{
    [Fact]
    public void split_action_tag_is_buffered_until_closing_bracket()
    {
        var parser = new TagHeaderBuffer();
        Assert.Null(parser.Feed("[").State);
        Assert.Null(parser.Feed("SIG").State);
        Assert.Null(parser.Feed("NATURE").State);
        var close = parser.Feed("]");
        Assert.Equal(PuppyState.Signature, close.State);
        Assert.Equal(string.Empty, close.Text);
        Assert.Equal("汪呜！", parser.Feed("汪呜！").Text);
    }

    [Fact]
    public void plain_text_defaults_to_talking()
    {
        var parser = new TagHeaderBuffer();
        var result = parser.Feed("今天也要开心");
        Assert.Equal(PuppyState.Talking, result.State);
        Assert.Equal("今天也要开心", result.Text);
    }

    [Fact]
    public void leading_whitespace_before_a_tag_is_tolerated()
    {
        var parser = new TagHeaderBuffer();
        var result = parser.Feed("  \n[HAPPY] 主人好呀");
        Assert.Equal(PuppyState.Happy, result.State);
        Assert.Equal("主人好呀", result.Text);
    }

    [Fact]
    public void v1_5_0_tags_map_to_the_four_new_animations()
    {
        Assert.Equal(PuppyState.Jump, new TagHeaderBuffer().Feed("[JUMP] 蹦").State);
        Assert.Equal(PuppyState.Spin, new TagHeaderBuffer().Feed("[SPIN] 转").State);
        Assert.Equal(PuppyState.Wave, new TagHeaderBuffer().Feed("[WAVE] 嗨").State);
        Assert.Equal(PuppyState.Laugh, new TagHeaderBuffer().Feed("[LAUGH] 哈").State);
    }

    [Fact]
    public void unknown_tag_degrades_to_talking_and_strips_the_tag()
    {
        var parser = new TagHeaderBuffer();
        var result = parser.Feed("[SMILE] 嘿嘿");
        Assert.Equal(PuppyState.Talking, result.State);
        Assert.Equal("嘿嘿", result.Text);
    }

    [Fact]
    public void unclosed_long_prefix_becomes_ordinary_text()
    {
        var parser = new TagHeaderBuffer();
        var result = parser.Feed("[THIS_IS_NOT_A_VALID_TAG");
        Assert.Equal(PuppyState.Talking, result.State);
        Assert.Equal("[THIS_IS_NOT_A_VALID_TAG", result.Text);
    }

    [Fact]
    public void finish_flushes_a_short_unclosed_buffer()
    {
        var parser = new TagHeaderBuffer();
        parser.Feed("[HAPPY");
        var result = parser.Finish();
        Assert.Equal(PuppyState.Talking, result.State);
        Assert.Equal("[HAPPY", result.Text);
    }
}

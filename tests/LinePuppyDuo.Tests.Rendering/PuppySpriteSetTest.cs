using LinePuppyDuo.Rendering;
using Xunit;

namespace LinePuppyDuo.Tests.Rendering;

/// <summary>
/// Locks the frame selection of the 3D sprite sheets: the sheet is a strip
/// of frames of one loop, and the pet picks the frame that belongs to the
/// current point of the state's clock.
/// </summary>
public class PuppySpriteSetTest
{
    [Fact]
    public void the_first_frame_is_picked_at_the_start_of_the_loop()
    {
        Assert.Equal(0, SpriteStrip.FrameIndexFor(0.0, 24, 3.4));
    }

    [Fact]
    public void the_last_frame_is_picked_just_before_the_loop_ends()
    {
        Assert.Equal(23, SpriteStrip.FrameIndexFor(3.39, 24, 3.4));
    }

    [Fact]
    public void the_animation_loops_seamlessly()
    {
        // the loop is 3.4 s long and holds 24 frames, so one frame is
        // 3.4 / 24 s wide
        Assert.Equal(0, SpriteStrip.FrameIndexFor(3.4, 24, 3.4));
        Assert.Equal(1, SpriteStrip.FrameIndexFor(3.4 + (3.4 / 24.0), 24, 3.4));
        Assert.Equal(12, SpriteStrip.FrameIndexFor(3.4 + (3.4 / 2.0), 24, 3.4));
    }

    [Fact]
    public void a_negative_clock_wraps_to_the_end_of_the_loop()
    {
        Assert.Equal(23, SpriteStrip.FrameIndexFor(-0.01, 24, 3.4));
    }

    [Fact]
    public void a_single_frame_always_picks_that_frame()
    {
        Assert.Equal(0, SpriteStrip.FrameIndexFor(2.5, 1, 3.4));
        Assert.Equal(0, SpriteStrip.FrameIndexFor(2.5, 0, 3.4));
    }

    [Fact]
    public void the_frame_layout_constants_match_the_rendered_sheets()
    {
        Assert.Equal(192, PuppySpriteSet.FrameSize);
        Assert.Equal(144, PuppySpriteSet.CharacterHeightPx);
        Assert.Equal(8, PuppySpriteSet.GroundPx);
    }
}

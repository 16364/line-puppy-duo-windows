using LinePuppyDuo.Core.Animation;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks <see cref="AnimationClock"/>: the frame-delta clamp ported from the
/// Kotlin <c>Choreographer</c> callback and the "first frame has zero delta"
/// rule that keeps a long stall from teleporting the animation.
/// </summary>
public class AnimationClockTest
{
    [Fact]
    public void delta_clamp_matches_the_kotlin_constant()
    {
        Assert.Equal(48, AnimationClock.MaxFrameDeltaMs);
        Assert.Equal(AnimationClock.MaxFrameDeltaMs, PetAnimator.MaxFrameDeltaMs);
    }

    [Fact]
    public void the_first_advance_reports_zero_delta()
    {
        var clock = new AnimationClock();

        Assert.False(clock.Started);
        Assert.Equal(0, clock.Advance(123_456L));
        Assert.True(clock.Started);
        Assert.Equal(0L, clock.NowMs);
        Assert.Equal(0, clock.LastDeltaMs);
    }

    [Fact]
    public void subsequent_advances_report_the_real_delta()
    {
        var clock = new AnimationClock();
        clock.Advance(1_000L);

        Assert.Equal(16, clock.Advance(1_016L));
        Assert.Equal(16L, clock.NowMs);
        Assert.Equal(0.016, clock.ElapsedSeconds, 6);

        Assert.Equal(33, clock.Advance(1_049L));
        Assert.Equal(49L, clock.NowMs);
    }

    [Fact]
    public void a_long_stall_is_clamped_to_48_ms()
    {
        var clock = new AnimationClock();
        clock.Advance(0L);

        Assert.Equal(48, clock.Advance(10_000L));
        Assert.Equal(48L, clock.NowMs);
        Assert.Equal(48, clock.LastDeltaMs);
    }

    [Fact]
    public void a_backwards_timestamp_is_treated_as_zero()
    {
        var clock = new AnimationClock();
        clock.Advance(5_000L);

        Assert.Equal(0, clock.Advance(4_900L));
        Assert.Equal(0L, clock.NowMs);
    }

    [Fact]
    public void reset_returns_the_clock_to_its_initial_state()
    {
        var clock = new AnimationClock();
        clock.Advance(0L);
        clock.Advance(16L);

        clock.Reset();

        Assert.False(clock.Started);
        Assert.Equal(0L, clock.NowMs);
        Assert.Equal(0, clock.LastDeltaMs);
    }
}

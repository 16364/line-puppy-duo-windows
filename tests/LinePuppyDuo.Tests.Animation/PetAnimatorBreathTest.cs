using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the breathing simulation: the 3.4 s idle period / 5.4 s sleep period,
/// the 0.05 calm amplitude and the 0.026 active amplitude, the "real delta
/// time" clock and the 48 ms per-frame delta clamp.
/// </summary>
/// <remarks>
/// The animator is advanced in fixed millisecond steps; no wall clock is read.
/// All float assertions use <see cref="FloatAssert.Tolerance"/> = 1e-4.
/// </remarks>
public class PetAnimatorBreathTest
{
    private static PetAnimator NewAnimator(PuppyCharacter character = PuppyCharacter.Maltese)
    {
        var animator = new PetAnimator(character, new Random(1234));
        animator.Tick(0L, 0);
        return animator;
    }

    private static void Advance(PetAnimator animator, int totalMs, int step = 20)
    {
        int remaining = totalMs;
        while (remaining > 0)
        {
            int delta = Math.Min(step, remaining);
            animator.Tick(delta);
            remaining -= delta;
        }
    }

    [Fact]
    public void the_breathing_constants_match_the_kotlin_original()
    {
        Assert.Equal(3.4f, PetAnimator.BreathPeriodIdle);
        Assert.Equal(5.4f, PetAnimator.BreathPeriodSleep);
        Assert.Equal(0.05f, PetAnimator.BreathAmplitudeCalm);
        Assert.Equal(0.026f, PetAnimator.BreathAmplitudeActive);
    }

    [Fact]
    public void idle_breathing_reaches_its_peak_at_a_quarter_period()
    {
        var animator = NewAnimator();

        Advance(animator, 850); // 3.4 s / 4

        FloatAssert.Near(0.85, animator.TimeSeconds, "the phase clock is real elapsed seconds");
        FloatAssert.Near(1.05f, animator.BreathScale, "1 + 0.05 * sin(pi/2)");
    }

    [Fact]
    public void idle_breathing_reaches_its_trough_at_three_quarter_period()
    {
        var animator = NewAnimator();

        Advance(animator, 2550); // 3 * 3.4 s / 4

        FloatAssert.Near(0.95f, animator.BreathScale, "1 + 0.05 * sin(3*pi/2)");
    }

    [Fact]
    public void idle_breathing_returns_to_one_after_a_full_period()
    {
        var animator = NewAnimator();

        Advance(animator, 3400);

        FloatAssert.Near(1f, animator.BreathScale);
    }

    [Fact]
    public void sleep_uses_the_slower_period()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Sleep);

        // The sleep period is 5.4 s, so a quarter period is 1.35 s.
        Advance(animator, 1350);
        FloatAssert.Near(1.05f, animator.BreathScale);

        Advance(animator, 1350); // half period
        FloatAssert.Near(1f, animator.BreathScale);

        Advance(animator, 1350); // three quarter period
        FloatAssert.Near(0.95f, animator.BreathScale);
    }

    [Theory]
    [InlineData(PuppyState.Happy)]
    [InlineData(PuppyState.Wave)]
    [InlineData(PuppyState.Jump)]
    public void non_calm_states_use_the_smaller_active_amplitude(PuppyState state)
    {
        var animator = NewAnimator();
        animator.PlayState(state, 0L); // no timeout: these states breathe the whole time

        Advance(animator, 850); // quarter of the 3.4 s period

        FloatAssert.Near(1.026f, animator.BreathScale, "1 + 0.026 * sin(pi/2)");
    }

    [Fact]
    public void dragged_uses_the_active_amplitude()
    {
        var animator = NewAnimator();
        animator.SetDragged(true);

        Advance(animator, 850);

        FloatAssert.Near(1.026f, animator.BreathScale);
    }

    [Fact]
    public void idle_breathing_stays_inside_its_amplitude_band()
    {
        var animator = NewAnimator();

        for (int elapsed = 0; elapsed <= 3400; elapsed += 100)
        {
            Advance(animator, 100);
            Assert.InRange(animator.BreathScale, 1f - 0.05f - 1e-4f, 1f + 0.05f + 1e-4f);
        }
    }

    [Fact]
    public void time_seconds_accumulates_the_real_delta_in_seconds()
    {
        var animator = NewAnimator();

        Advance(animator, 1000);

        FloatAssert.Near(1.0, animator.TimeSeconds);
        Assert.Equal(1000L, animator.NowMs);
    }

    [Fact]
    public void a_single_tick_delta_is_clamped_to_48_ms()
    {
        var animator = new PetAnimator();

        animator.Tick(500); // would be 0.5 s, clamp to 0.048 s

        FloatAssert.Near(0.048, animator.TimeSeconds);
    }

    [Fact]
    public void a_negative_tick_delta_is_clamped_to_zero()
    {
        var animator = new PetAnimator();
        animator.Tick(20);
        float before = animator.BreathScale;

        animator.Tick(-30);

        Assert.Equal(0.02, animator.TimeSeconds, 6);
        Assert.Equal(before, animator.BreathScale);
    }

    [Fact]
    public void the_timestamp_tick_advances_state_time_but_clamps_the_animation_clock()
    {
        var animator = new PetAnimator();
        animator.Tick(0L, 0);

        animator.Tick(1000L, 100); // the schedule jumps 1000 ms, the simulation only 48 ms

        Assert.Equal(1000L, animator.NowMs);
        FloatAssert.Near(0.048, animator.TimeSeconds);
    }

    [Fact]
    public void the_phase_clock_does_not_depend_on_the_frame_rate()
    {
        var atSixtyFps = NewAnimator();
        var atThirtyFps = NewAnimator();

        for (int index = 0; index < 20; index++)
        {
            atSixtyFps.Tick(16);
        }

        for (int index = 0; index < 10; index++)
        {
            atThirtyFps.Tick(32);
        }

        // Both ran 320 ms of real time, so the sine-driven breathing agrees.
        FloatAssert.Near(atSixtyFps.TimeSeconds, atThirtyFps.TimeSeconds);
        FloatAssert.Near(atSixtyFps.BreathScale, atThirtyFps.BreathScale);
    }
}

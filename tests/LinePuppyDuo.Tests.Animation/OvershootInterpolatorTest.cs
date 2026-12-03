using LinePuppyDuo.Core.Animation;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the <see cref="OvershootInterpolator"/> used by the character switch
/// ("poof") scale ramp, i.e. Android's default tension-2 overshoot curve.
/// </summary>
/// <remarks>
/// Formula: <c>t = input - 1; t2 = t*t; result = t2*((tension+1)*t + tension) + 1</c>
/// with <c>tension = 2</c>. It starts at 0, rises above 1 (peak
/// <c>275/243 = 1.1316872</c> at <c>input = 5/9</c>) and settles back on 1.
/// Float assertions use a 1e-6 tolerance because the values here are simple
/// rationals, not accumulated simulation state.
/// </remarks>
public class OvershootInterpolatorTest
{
    private const float Exact = 1e-6f;

    [Fact]
    public void tension_matches_androids_default()
    {
        Assert.Equal(2f, OvershootInterpolator.Tension);
    }

    [Fact]
    public void at_zero_returns_zero()
    {
        Assert.Equal(0f, OvershootInterpolator.Interpolate(0f), 6);
    }

    [Fact]
    public void at_one_returns_one()
    {
        Assert.Equal(1f, OvershootInterpolator.Interpolate(1f), 6);
    }

    [Fact]
    public void around_one_half_the_curve_overshoots_above_one()
    {
        float value = OvershootInterpolator.Interpolate(0.5f);

        Assert.True(value > 1f, $"expected an overshoot above 1 but got {value}");
        Assert.Equal(1.125f, value, 6);
    }

    [Fact]
    public void quarter_and_three_quarter_points_match_the_closed_form()
    {
        Assert.Equal(0.859375f, OvershootInterpolator.Interpolate(0.25f), 6);
        Assert.Equal(1.078125f, OvershootInterpolator.Interpolate(0.75f), 6);
    }

    [Fact]
    public void the_peak_is_at_five_ninths()
    {
        float peak = OvershootInterpolator.Interpolate(5f / 9f);

        Assert.Equal(275f / 243f, peak, 5);
        Assert.True(peak > OvershootInterpolator.Interpolate(0.5f));
        Assert.True(peak > OvershootInterpolator.Interpolate(0.7f));
    }

    [Fact]
    public void it_is_strictly_increasing_from_zero_to_the_peak()
    {
        float previous = OvershootInterpolator.Interpolate(0f);
        for (int step = 1; step <= 100; step++)
        {
            float x = (5f / 9f) * step / 100f;
            float value = OvershootInterpolator.Interpolate(x);
            Assert.True(value > previous, $"curve must rise: f({x})={value} <= previous {previous}");
            previous = value;
        }
    }

    [Fact]
    public void after_the_peak_it_settles_back_down_towards_one()
    {
        float peak = OvershootInterpolator.Interpolate(5f / 9f);
        float at075 = OvershootInterpolator.Interpolate(0.75f);
        float at090 = OvershootInterpolator.Interpolate(0.9f);

        Assert.True(at075 < peak);
        Assert.True(at090 < at075);
        Assert.True(at090 > 1f);
        Assert.Equal(1f, OvershootInterpolator.Interpolate(1f), 6);
    }

    [Fact]
    public void it_stays_above_one_for_the_whole_decelerating_half()
    {
        for (int step = 1; step < 100; step++)
        {
            float x = 0.5f + 0.5f * step / 100f;
            // x in (0.5, 1): the curve is still above 1 until exactly 1.
            Assert.True(OvershootInterpolator.Interpolate(x) > 1f, $"expected overshoot at {x}");
        }
    }

    [Fact]
    public void monotonic_check_is_repeatable_at_the_documented_samples()
    {
        // A handful of explicit samples for quick human eyeballing.
        Assert.Equal(0f, OvershootInterpolator.Interpolate(0f), 6);
        Assert.Equal(0.859375f, OvershootInterpolator.Interpolate(0.25f), 6);
        Assert.Equal(1.125f, OvershootInterpolator.Interpolate(0.5f), 6);
        Assert.Equal(1.1316872f, OvershootInterpolator.Interpolate(5f / 9f), 3);
        Assert.Equal(1.078125f, OvershootInterpolator.Interpolate(0.75f), 6);
        Assert.Equal(1f, OvershootInterpolator.Interpolate(1f), 6);
        Assert.True(Exact > 0f);
    }
}

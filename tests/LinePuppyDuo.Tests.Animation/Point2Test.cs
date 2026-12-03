using LinePuppyDuo.Core.Animation;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the small value type <see cref="Point2"/> that every animation point
/// goes through: equality, component-wise arithmetic and uniform scaling.
/// </summary>
public class Point2Test
{
    [Fact]
    public void zero_is_the_origin()
    {
        Assert.Equal(0f, Point2.Zero.X);
        Assert.Equal(0f, Point2.Zero.Y);
        Assert.Equal(new Point2(0f, 0f), Point2.Zero);
    }

    [Fact]
    public void equality_compares_both_coordinates()
    {
        var point = new Point2(1.5f, -2f);

        Assert.Equal(point, new Point2(1.5f, -2f));
        Assert.NotEqual(point, new Point2(1.5f, -2.5f));
        Assert.True(point == new Point2(1.5f, -2f));
        Assert.True(point != new Point2(0f, 0f));
    }

    [Fact]
    public void addition_and_subtraction_are_component_wise()
    {
        var left = new Point2(1f, 2f);
        var right = new Point2(3f, 5f);

        Assert.Equal(new Point2(4f, 7f), left + right);
        Assert.Equal(new Point2(-2f, -3f), left - right);
    }

    [Fact]
    public void scaling_multiplies_both_components()
    {
        var point = new Point2(2f, -3f);

        Assert.Equal(new Point2(6f, -9f), point * 3f);
    }
}

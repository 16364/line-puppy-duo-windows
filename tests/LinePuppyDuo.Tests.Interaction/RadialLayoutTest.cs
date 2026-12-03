using LinePuppyDuo.Core.Interaction;
using Xunit;

namespace LinePuppyDuo.Tests.Interaction;

/// <summary>
/// Tests for the radial menu layout maths.
/// </summary>
/// <remarks>
/// The Kotlin original has no unit test for the radial menu (it is painted on a
/// Canvas), so these cases pin down the geometry that the Windows port has to
/// reproduce exactly.
/// </remarks>
public class RadialLayoutTest
{
    /// <summary>1dp == 1px, so the expected numbers stay readable.</summary>
    private const float Scale = 1f;

    [Fact]
    public void MenuCentreFallsBackToTheScreenCentreWhenTheSafeAreaIsInverted()
    {
        // The safe area needs 2 * (orbit + button + margin) = 272 px, so a
        // 200 px wide screen cannot host the menu anywhere else.
        var result = RadialLayout.Compute(200, 200, 10f, 10f, Scale);

        // The Kotlin original moves the centre in place when it shifts the fan
        // into the safe area, so the fallback centre is the reported centre
        // minus the shift.
        Assert.Equal(100d, (double)(result.MenuCenterX - result.ShiftX), 3);
        Assert.Equal(100d, (double)(result.MenuCenterY - result.ShiftY), 3);
    }

    [Fact]
    public void TheAnchorIsClampedIntoTheSafeArea()
    {
        // The centre has to stay orbit + button + margin away from every edge.
        var result = RadialLayout.Compute(1080, 1920, 0f, 0f, Scale);

        Assert.Equal(136d, (double)result.MenuCenterX, 3);
        Assert.Equal(136d, (double)result.MenuCenterY, 3);
    }

    [Fact]
    public void DirectionDegeneratesToMinusHalfPiWhenTheMenuSitsOnTheScreenCentre()
    {
        var result = RadialLayout.Compute(1080, 1920, 540f, 960f, Scale);

        Assert.Equal(-MathF.PI / 2f, result.Direction, 5);
    }

    [Fact]
    public void TheFanOpensTowardsTheScreenCentre()
    {
        // Anchor in the top left corner: the fan has to point down and right.
        var result = RadialLayout.Compute(1080, 1920, 100f, 100f, Scale);

        Assert.InRange(result.Direction, 0f, MathF.PI / 2f);
    }

    [Fact]
    public void SixButtonsAreSpreadOverAHalfTurnInStepsOf36Degrees()
    {
        var result = RadialLayout.Compute(1080, 1920, 540f, 960f, Scale);

        Assert.Equal(RadialLayout.ButtonCount, result.Buttons.Count);

        for (var index = 1; index < result.Buttons.Count; index++)
        {
            var step = (result.Buttons[index].Angle - result.Buttons[index - 1].Angle) * 180f / MathF.PI;
            Assert.Equal(36d, (double)step, 3);
        }

        // The whole fan spans exactly 180 degrees.
        var span = (result.Buttons[5].Angle - result.Buttons[0].Angle) * 180f / MathF.PI;
        Assert.Equal(180d, (double)span, 3);
    }

    [Fact]
    public void TheButtonsSitOnTheOrbit()
    {
        var result = RadialLayout.Compute(1080, 1920, 540f, 960f, Scale);

        foreach (var button in result.Buttons)
        {
            var dx = button.CenterX - result.MenuCenterX;
            var dy = button.CenterY - result.MenuCenterY;
            Assert.Equal(94d, (double)MathF.Sqrt(dx * dx + dy * dy), 3);
        }
    }

    [Fact]
    public void TheWholeFanIsShiftedInsteadOfClampingEveryButton()
    {
        // A screen that is too small for the safe area: the raw fan pokes out
        // and has to move as one piece, otherwise the circles would overlap.
        var result = RadialLayout.Compute(200, 200, 10f, 10f, Scale);

        Assert.True(result.ShiftX > 0f);
        Assert.True(result.ShiftY > 0f);

        // The near edge now sits exactly on the safe-area limit...
        var leftLimit = RadialLayout.MarginDp + RadialLayout.ButtonRadiusDp;
        var topLimit = RadialLayout.MarginDp + RadialLayout.ButtonRadiusDp;
        Assert.Equal((double)leftLimit, (double)result.Buttons.Min(button => button.CenterX), 3);
        Assert.Equal((double)topLimit, (double)result.Buttons.Min(button => button.CenterY), 3);

        // ...and the fan moved as one piece: every button is still exactly one
        // orbit radius away from the (also moved) menu centre.
        foreach (var button in result.Buttons)
        {
            var dx = button.CenterX - result.MenuCenterX;
            var dy = button.CenterY - result.MenuCenterY;
            Assert.Equal(94d, (double)MathF.Sqrt(dx * dx + dy * dy), 3);
        }
    }

    [Fact]
    public void TheButtonsStayInsideTheSafeArea()
    {
        var result = RadialLayout.Compute(1080, 1920, 540f, 960f, Scale, statusBarTop: 48, navBarHeight: 72);

        var leftLimit = RadialLayout.MarginDp + RadialLayout.ButtonRadiusDp;
        var rightLimit = 1080f - leftLimit;
        var topLimit = 48f + leftLimit;
        var bottomLimit = 1920f - 72f - leftLimit;

        foreach (var button in result.Buttons)
        {
            Assert.InRange(button.CenterX, leftLimit, rightLimit);
            Assert.InRange(button.CenterY, topLimit, bottomLimit);
        }
    }

    [Fact]
    public void TheLabelsStayAboveTheNavigationBar()
    {
        var result = RadialLayout.Compute(1080, 1920, 540f, 1800f, Scale, statusBarTop: 48, navBarHeight: 72);

        foreach (var button in result.Buttons)
        {
            Assert.True(button.LabelY <= 1920f - 72f - RadialLayout.LabelBottomInsetDp);
        }
    }

    [Fact]
    public void TheLayoutScalesWithTheDpiFactor()
    {
        var result = RadialLayout.Compute(2160, 3840, 1080f, 1920f, 2f);

        Assert.Equal(52d, (double)result.ButtonRadius, 3);
        Assert.Equal(188d, (double)result.OrbitRadius, 3);
        Assert.Equal(32d, (double)result.Margin, 3);
    }
}

using LinePuppyDuo.Core.Interaction;
using Xunit;

namespace LinePuppyDuo.Tests.Interaction;

/// <summary>
/// Tests for the speech bubble placement and tail geometry.
/// </summary>
/// <remarks>
/// The Kotlin original has no unit test for the bubble (it lives inside a
/// WindowManager transaction), so these cases pin down the geometry that the
/// Windows port has to reproduce exactly.
/// </remarks>
public class BubbleLayoutTest
{
    /// <summary>1dp == 1px, so the expected numbers stay readable.</summary>
    private const float Scale = 1f;

    [Fact]
    public void TheBubbleSitsAboveThePetWhenThereIsRoom()
    {
        var result = BubbleLayout.Compute(
            screenWidth: 1080,
            screenHeight: 1920,
            petX: 390,
            petY: 900,
            petWidth: 300,
            bubbleWidth: 240,
            bubbleHeight: 60,
            statusBarTop: 40,
            navBarHeight: 0,
            scale: Scale);

        Assert.True(result.ShowAbove);
        Assert.False(result.TailAtTop);

        // 900 + 300 * 0.24 - 60
        Assert.Equal(912d, (double)result.Y, 3);

        // The bubble is centred on the pet: 390 + 300 / 2 - 240 / 2
        Assert.Equal(420d, (double)result.X, 3);
        Assert.Equal(120d, (double)result.TailCenterX, 3);
    }

    [Fact]
    public void TheBubbleFlipsBelowThePetNearTheTopEdge()
    {
        var result = BubbleLayout.Compute(
            screenWidth: 1080,
            screenHeight: 1920,
            petX: 390,
            petY: 0,
            petWidth: 300,
            bubbleWidth: 240,
            bubbleHeight: 60,
            statusBarTop: 40,
            navBarHeight: 0,
            scale: Scale);

        Assert.False(result.ShowAbove);
        Assert.True(result.TailAtTop);

        // 0 + 300 * 0.91
        Assert.Equal(273d, (double)result.Y, 3);
    }

    [Fact]
    public void TheBubbleXIsClampedInsideTheScreen()
    {
        var result = BubbleLayout.Compute(
            screenWidth: 1080,
            screenHeight: 1920,
            petX: 1000,
            petY: 900,
            petWidth: 300,
            bubbleWidth: 240,
            bubbleHeight: 60,
            statusBarTop: 40,
            navBarHeight: 0,
            scale: Scale);

        // 1080 - 240 - 12
        Assert.Equal(828d, (double)result.X, 3);

        // The pet centre is now outside of the bubble, so the tail has to be
        // clamped back into the bubble body by the tail geometry.
        Assert.Equal(322d, (double)result.TailCenterX, 3);
    }

    [Fact]
    public void TheBubbleYIsClampedInsideTheWorkArea()
    {
        var result = BubbleLayout.Compute(
            screenWidth: 1080,
            screenHeight: 1920,
            petX: 390,
            petY: 1900,
            petWidth: 300,
            bubbleWidth: 240,
            bubbleHeight: 60,
            statusBarTop: 40,
            navBarHeight: 100,
            scale: Scale);

        // 1920 - 100 - 60 - 8
        Assert.Equal(1752d, (double)result.Y, 3);
    }

    [Fact]
    public void AnUnmeasuredBubbleFallsBackToTheMinimumSize()
    {
        var result = BubbleLayout.Compute(
            screenWidth: 1080,
            screenHeight: 1920,
            petX: 390,
            petY: 900,
            petWidth: 300,
            bubbleWidth: 0,
            bubbleHeight: 0,
            statusBarTop: 40,
            navBarHeight: 0,
            scale: Scale);

        Assert.Equal(120d, (double)result.BubbleWidth, 3);
        Assert.Equal(44d, (double)result.BubbleHeight, 3);
    }

    [Fact]
    public void TheMaxWidthIsCappedByTheScreenWidth()
    {
        Assert.Equal(210, BubbleLayout.ComputeMaxWidth(1080, Scale));
        Assert.Equal(176, BubbleLayout.ComputeMaxWidth(200, Scale));
    }

    [Fact]
    public void TheTailCentreStaysInsideTheRoundedCorners()
    {
        // The tail would like to sit at x = 322, which is outside of the
        // 240 px wide bubble, so it is pulled back to the corner radius.
        var tail = BubbleLayout.ComputeTail(
            boundsLeft: 0f,
            boundsTop: 0f,
            boundsRight: 240f,
            boundsBottom: 60f,
            tailAtTop: false,
            tailCenterX: 322f,
            scale: Scale);

        Assert.True(tail.IsVisible);

        // 240 - 1.25 (half the stroke) - 18 (corner radius)
        Assert.Equal(220.75d, (double)tail.CenterX, 3);
        Assert.Equal(50d, (double)tail.BaseY, 3);
        Assert.Equal(60d, (double)tail.TipY, 3);
        Assert.Equal(8d, (double)tail.HalfWidth, 3);
        Assert.Equal(10d, (double)tail.Height, 3);
    }

    [Fact]
    public void TheTailFlipsWithTheBubble()
    {
        var tail = BubbleLayout.ComputeTail(
            boundsLeft: 0f,
            boundsTop: 0f,
            boundsRight: 240f,
            boundsBottom: 60f,
            tailAtTop: true,
            tailCenterX: 120f,
            scale: Scale);

        Assert.True(tail.IsVisible);
        Assert.Equal(120d, (double)tail.CenterX, 3);
        Assert.Equal(10d, (double)tail.BaseY, 3);
        Assert.Equal(0d, (double)tail.TipY, 3);
    }

    [Fact]
    public void TheTailFallsBackToTheCentreOfTheBubble()
    {
        var tail = BubbleLayout.ComputeTail(
            boundsLeft: 0f,
            boundsTop: 0f,
            boundsRight: 240f,
            boundsBottom: 60f,
            tailAtTop: false,
            tailCenterX: 0f,
            scale: Scale);

        // (1.25 + 238.75) / 2
        Assert.Equal(120d, (double)tail.CenterX, 3);
    }

    [Fact]
    public void TheTailIsHiddenWhenTheBubbleIsTooSmall()
    {
        var tail = BubbleLayout.ComputeTail(
            boundsLeft: 0f,
            boundsTop: 0f,
            boundsRight: 4f,
            boundsBottom: 4f,
            tailAtTop: false,
            tailCenterX: 2f,
            scale: Scale);

        Assert.False(tail.IsVisible);
    }

    [Fact]
    public void TheTailPaddingFlipsWithTheTail()
    {
        var below = BubbleLayout.ComputeTailPadding(tailAtTop: false, scale: Scale);
        Assert.Equal(16, below.Left);
        Assert.Equal(12, below.Top);
        Assert.Equal(16, below.Right);
        Assert.Equal(22, below.Bottom);

        var above = BubbleLayout.ComputeTailPadding(tailAtTop: true, scale: Scale);
        Assert.Equal(16, above.Left);
        Assert.Equal(22, above.Top);
        Assert.Equal(16, above.Right);
        Assert.Equal(12, above.Bottom);
    }

    [Fact]
    public void DpConversionRoundsInTheServiceAndTruncatesInTheView()
    {
        // The service rounds its dp conversion, the view truncates it. At a
        // scale of 1.25 the two differ by one pixel.
        Assert.Equal(263, BubbleLayout.ComputeMaxWidth(2160, 1.25f));

        var padding = BubbleLayout.ComputeTailPadding(tailAtTop: true, scale: 1.25f);
        Assert.Equal(20, padding.Left);
        Assert.Equal(27, padding.Top);
        Assert.Equal(20, padding.Right);
        Assert.Equal(15, padding.Bottom);
    }
}

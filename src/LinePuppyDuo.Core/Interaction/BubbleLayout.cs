namespace LinePuppyDuo.Core.Interaction;

/// <summary>
/// The padding of the speech bubble, in pixels.
/// </summary>
/// <param name="Left">Left padding, in pixels.</param>
/// <param name="Top">Top padding, in pixels.</param>
/// <param name="Right">Right padding, in pixels.</param>
/// <param name="Bottom">Bottom padding, in pixels.</param>
public readonly record struct BubblePadding(int Left, int Top, int Right, int Bottom);

/// <summary>
/// The geometry of the bubble tail, in pixels, relative to the bubble's own
/// bounds.
/// </summary>
/// <param name="CenterX">
/// Horizontal centre of the tail, already clamped into the rounded corner
/// range of the bubble body.
/// </param>
/// <param name="BaseY">Y where the tail meets the bubble body, in pixels.</param>
/// <param name="TipY">Y of the tail tip, in pixels.</param>
/// <param name="HalfWidth">Half of the tail's width, in pixels.</param>
/// <param name="Height">Height of the tail, in pixels.</param>
/// <param name="IsVisible">
/// <c>false</c> when the bubble bounds are too small to hold a body and a tail
/// at all; the Android original simply skips drawing in that case.
/// </param>
public readonly record struct BubbleTailGeometry(
    float CenterX,
    float BaseY,
    float TipY,
    float HalfWidth,
    float Height,
    bool IsVisible);

/// <summary>
/// Where the speech bubble has to be placed, and how its tail has to be drawn.
/// </summary>
/// <param name="X">Left edge of the bubble, in pixels (screen coordinates).</param>
/// <param name="Y">Top edge of the bubble, in pixels (screen coordinates).</param>
/// <param name="ShowAbove">
/// <c>true</c> when the bubble sits above the pet, <c>false</c> when it has to
/// flip below the pet.
/// </param>
/// <param name="TailAtTop">
/// <c>true</c> when the tail points up (the bubble is below the pet),
/// <c>false</c> when it points down.
/// </param>
/// <param name="TailCenterX">
/// Horizontal centre of the tail, in pixels, relative to the bubble's left edge.
/// </param>
/// <param name="MaxWidth">
/// The width the bubble must be measured with, in pixels
/// (<c>min(210dp, screenWidth - 24dp)</c>).
/// </param>
/// <param name="BubbleWidth">Width of the measured bubble, in pixels.</param>
/// <param name="BubbleHeight">Height of the measured bubble, in pixels.</param>
public sealed record BubbleLayoutResult(
    float X,
    float Y,
    bool ShowAbove,
    bool TailAtTop,
    float TailCenterX,
    int MaxWidth,
    float BubbleWidth,
    float BubbleHeight);

/// <summary>
/// Layout and positioning maths for the pet's speech bubble.
/// </summary>
/// <remarks>
/// <para>
/// Ported 1:1 from the <c>applyBubblePosition</c> function of
/// <c>app/src/main/java/com/linepuppy/app/service/PetOverlayService.kt</c> and
/// from the tail / padding geometry of
/// <c>app/src/main/java/com/linepuppy/app/ui/overlay/SpeechBubbleView.kt</c>.
/// The Canvas painting stays in the platform layer.
/// </para>
///
/// <para>
/// The <c>dp</c> constants are multiplied by <c>scale</c> (the display's dpi
/// factor, <c>1.0</c> meaning "1dp == 1px") to obtain pixels; every other
/// input and output is already in pixels.
/// </para>
/// </remarks>
public static class BubbleLayout
{
    /// <summary>Maximum width of the bubble, in dp.</summary>
    public const int MaxWidthDp = 210;

    /// <summary>Horizontal padding of the bubble text, in dp.</summary>
    public const int HorizontalPaddingDp = 16;

    /// <summary>Vertical padding of the bubble text, in dp.</summary>
    public const int VerticalPaddingDp = 12;

    /// <summary>Height of the bubble tail, in dp.</summary>
    public const int TailHeightDp = 10;

    /// <summary>Width of the bubble tail, in dp.</summary>
    public const int TailWidthDp = 16;

    /// <summary>Corner radius of the bubble body, in dp.</summary>
    public const int CornerRadiusDp = 18;

    /// <summary>Stroke width of the bubble outline, in dp.</summary>
    public const float StrokeWidthDp = 2.5f;

    /// <summary>Minimum distance between the bubble and the screen edge, in dp.</summary>
    public const int EdgeMarginDp = 12;

    /// <summary>Minimum distance between the bubble and the status bar, in dp.</summary>
    public const int StatusBarGapDp = 8;

    /// <summary>Screen margin subtracted from the available bubble width, in dp.</summary>
    public const int ScreenMarginDp = 24;

    /// <summary>Width used when the bubble has not been measured yet, in dp.</summary>
    public const int FallbackWidthDp = 120;

    /// <summary>Minimum height of the bubble, in dp.</summary>
    public const int FallbackHeightDp = 44;

    /// <summary>
    /// Position of the pet's head top, as a fraction of the pet window width.
    /// </summary>
    public const float AboveAnchorRatio = 0.24f;

    /// <summary>
    /// Position of the pet's body bottom, as a fraction of the pet window width.
    /// </summary>
    public const float BelowAnchorRatio = 0.91f;

    /// <summary>
    /// The width the bubble has to be measured with: <c>min(210dp, screenWidth - 24dp)</c>.
    /// </summary>
    /// <param name="screenWidth">Width of the screen, in pixels.</param>
    /// <param name="scale">The dpi scale factor; <c>1.0</c> means "1dp == 1px".</param>
    /// <returns>The maximum bubble width, in pixels.</returns>
    public static int ComputeMaxWidth(int screenWidth, float scale) =>
        Math.Min(DpRound(MaxWidthDp, scale), screenWidth - DpRound(ScreenMarginDp, scale));

    /// <summary>
    /// Computes where the speech bubble has to be placed relative to the pet.
    /// </summary>
    /// <param name="screenWidth">Width of the screen, in pixels.</param>
    /// <param name="screenHeight">Height of the screen, in pixels.</param>
    /// <param name="petX">Left edge of the pet window, in pixels.</param>
    /// <param name="petY">Top edge of the pet window, in pixels.</param>
    /// <param name="petWidth">Width of the pet window, in pixels.</param>
    /// <param name="bubbleWidth">Measured width of the bubble, in pixels.</param>
    /// <param name="bubbleHeight">Measured height of the bubble, in pixels.</param>
    /// <param name="statusBarTop">
    /// Height of the status bar / top work-area inset, in pixels. Android reads
    /// this from the system; Windows passes the top of
    /// <c>SystemParameters.WorkArea</c>.
    /// </param>
    /// <param name="navBarHeight">
    /// Height of the navigation bar / bottom work-area inset, in pixels.
    /// </param>
    /// <param name="scale">
    /// The dpi scale factor; <c>1.0</c> means "1dp == 1px".
    /// </param>
    /// <returns>The computed bubble placement.</returns>
    public static BubbleLayoutResult Compute(
        int screenWidth,
        int screenHeight,
        int petX,
        int petY,
        int petWidth,
        int bubbleWidth,
        int bubbleHeight,
        int statusBarTop,
        int navBarHeight,
        float scale)
    {
        var maxWidth = ComputeMaxWidth(screenWidth, scale);

        // A bubble that has not been measured yet still needs a usable size.
        var width = bubbleWidth <= 0 ? DpRound(FallbackWidthDp, scale) : bubbleWidth;
        var height = Math.Max(bubbleHeight, DpRound(FallbackHeightDp, scale));

        // Design-space head top is 34/140 and body bottom is 126/140; derive
        // them from the current window size so the bubble follows the scale
        // slider instead of using fixed 140dp offsets.
        var aboveY = petY + petWidth * AboveAnchorRatio - height;
        var belowY = petY + petWidth * BelowAnchorRatio;
        var showAbove = aboveY >= statusBarTop + DpRound(StatusBarGapDp, scale);

        var minY = (float)(statusBarTop + DpRound(StatusBarGapDp, scale));
        var maxY = Math.Max(
            minY,
            (float)(screenHeight - navBarHeight - height - DpRound(StatusBarGapDp, scale)));
        var y = Math.Clamp(showAbove ? aboveY : belowY, minY, maxY);

        var minX = (float)DpRound(EdgeMarginDp, scale);
        var maxX = Math.Max(
            minX,
            (float)(screenWidth - width - DpRound(EdgeMarginDp, scale)));
        var petCenterX = petX + petWidth / 2f;
        var x = Math.Clamp(petCenterX - width / 2f, minX, maxX);

        return new BubbleLayoutResult(
            x,
            y,
            showAbove,
            !showAbove,
            petCenterX - x,
            maxWidth,
            width,
            height);
    }

    /// <summary>
    /// Computes the padding of the bubble. The tail needs room on the side it
    /// points to, so the padding flips together with the tail.
    /// </summary>
    /// <param name="tailAtTop"><c>true</c> when the tail points up.</param>
    /// <param name="scale">The dpi scale factor; <c>1.0</c> means "1dp == 1px".</param>
    /// <returns>The bubble padding, in pixels.</returns>
    public static BubblePadding ComputeTailPadding(bool tailAtTop, float scale)
    {
        var horizontal = DpTruncate(HorizontalPaddingDp, scale);
        var baseVertical = DpTruncate(VerticalPaddingDp, scale);
        var tail = DpTruncate(TailHeightDp, scale);

        return new BubblePadding(
            horizontal,
            baseVertical + (tailAtTop ? tail : 0),
            horizontal,
            baseVertical + (tailAtTop ? 0 : tail));
    }

    /// <summary>
    /// Computes the geometry of the bubble tail inside the bubble's own bounds.
    /// </summary>
    /// <param name="boundsLeft">Left edge of the bubble, in pixels.</param>
    /// <param name="boundsTop">Top edge of the bubble, in pixels.</param>
    /// <param name="boundsRight">Right edge of the bubble, in pixels.</param>
    /// <param name="boundsBottom">Bottom edge of the bubble, in pixels.</param>
    /// <param name="tailAtTop"><c>true</c> when the tail points up.</param>
    /// <param name="tailCenterX">
    /// Requested horizontal centre of the tail, in pixels, relative to the
    /// bubble's left edge. Values <c>&lt;= 0</c> fall back to the centre of the
    /// bubble body.
    /// </param>
    /// <param name="scale">The dpi scale factor; <c>1.0</c> means "1dp == 1px".</param>
    /// <returns>The tail geometry, in pixels.</returns>
    public static BubbleTailGeometry ComputeTail(
        float boundsLeft,
        float boundsTop,
        float boundsRight,
        float boundsBottom,
        bool tailAtTop,
        float tailCenterX,
        float scale)
    {
        var half = StrokeWidthDp * scale / 2f;
        var tailHeight = TailHeightDp * scale;
        var tailHalfWidth = TailWidthDp * scale / 2f;
        var radius = CornerRadiusDp * scale;

        var left = boundsLeft + half;
        var right = boundsRight - half;
        var top = tailAtTop ? boundsTop + tailHeight : boundsTop + half;
        var bottom = tailAtTop ? boundsBottom - half : boundsBottom - tailHeight;

        // Not enough room for a body and a tail at the same time: the Android
        // original skips drawing the bubble altogether.
        if (right <= left || bottom <= top)
        {
            return new BubbleTailGeometry(0f, 0f, 0f, tailHalfWidth, tailHeight, false);
        }

        var rawCenter = tailCenterX > 0f ? tailCenterX : (left + right) / 2f;

        // The tail must not run past the rounded corners of the bubble body.
        var minCenter = Math.Min(left + radius, right - radius);
        var maxCenter = Math.Max(left + radius, right - radius);
        var center = Math.Clamp(rawCenter, minCenter, maxCenter);

        var baseY = tailAtTop ? top : bottom;
        var tipY = tailAtTop ? boundsTop : boundsBottom;

        return new BubbleTailGeometry(center, baseY, tipY, tailHalfWidth, tailHeight, true);
    }

    // The Kotlin service converts dp with `(value * density).roundToInt()`, which
    // rounds halves towards positive infinity - unlike MathF.Round's default
    // banker's rounding.
    private static int DpRound(int value, float scale) =>
        (int)MathF.Round(value * scale, MidpointRounding.ToPositiveInfinity);

    // The Kotlin view converts dp with `(value * density).toInt()`, i.e. it
    // truncates towards zero.
    private static int DpTruncate(int value, float scale) => (int)(value * scale);
}

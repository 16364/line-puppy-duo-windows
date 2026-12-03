namespace LinePuppyDuo.Core.Interaction;

/// <summary>
/// One button of the radial menu.
/// </summary>
/// <param name="CenterX">Centre of the button, in pixels.</param>
/// <param name="CenterY">Centre of the button, in pixels.</param>
/// <param name="Angle">
/// Angle of the button on the orbit, in radians, measured from the positive
/// X axis and growing counter-clockwise (the same convention as
/// <see cref="Math.Atan2(double, double)"/>).
/// </param>
/// <param name="LabelY">
/// Baseline of the button label, in pixels; already clamped so it never
/// disappears behind the navigation bar.
/// </param>
public readonly record struct RadialButtonLayout(float CenterX, float CenterY, float Angle, float LabelY);

/// <summary>
/// The computed layout of the radial menu.
/// </summary>
/// <param name="MenuCenterX">Centre of the menu orbit, in pixels.</param>
/// <param name="MenuCenterY">Centre of the menu orbit, in pixels.</param>
/// <param name="Direction">
/// Direction the fan opens towards, in radians. The six buttons are spread
/// symmetrically around it.
/// </param>
/// <param name="ShiftX">
/// Horizontal translation that was applied to the whole fan so it fits into
/// the safe area, in pixels.
/// </param>
/// <param name="ShiftY">
/// Vertical translation that was applied to the whole fan so it fits into the
/// safe area, in pixels.
/// </param>
/// <param name="ButtonRadius">Radius of a button, in pixels.</param>
/// <param name="OrbitRadius">Radius of the orbit the buttons sit on, in pixels.</param>
/// <param name="Margin">Margin kept between the buttons and the screen edge, in pixels.</param>
/// <param name="Buttons">The six buttons, in menu order.</param>
public sealed record RadialLayoutResult(
    float MenuCenterX,
    float MenuCenterY,
    float Direction,
    float ShiftX,
    float ShiftY,
    float ButtonRadius,
    float OrbitRadius,
    float Margin,
    IReadOnlyList<RadialButtonLayout> Buttons);

/// <summary>
/// Layout maths for the radial quick menu.
/// </summary>
/// <remarks>
/// <para>
/// Ported 1:1 from the <c>computeLayout</c> function of
/// <c>app/src/main/java/com/linepuppy/app/ui/overlay/RadialMenuOverlay.kt</c>.
/// Only the geometry is ported - the Canvas painting and the touch handling
/// stay in the platform layer.
/// </para>
///
/// <para>
/// All constants below are expressed in <c>dp</c>; multiply them by
/// <c>scale</c> (the display's dpi factor, <c>1.0</c> meaning "1dp == 1px")
/// to obtain pixels. The screen and anchor inputs are already in pixels.
/// </para>
/// </remarks>
public static class RadialLayout
{
    /// <summary>Number of buttons on the radial menu.</summary>
    public const int ButtonCount = 6;

    /// <summary>Radius of a single menu button, in dp.</summary>
    public const float ButtonRadiusDp = 26f;

    /// <summary>Radius of the orbit the buttons are placed on, in dp.</summary>
    public const float OrbitRadiusDp = 94f;

    /// <summary>Margin kept between the buttons and the screen edge, in dp.</summary>
    public const float MarginDp = 16f;

    /// <summary>Gap between a button's bottom edge and its label baseline, in dp.</summary>
    public const float LabelGapDp = 15f;

    /// <summary>Inset kept between the lowest label and the navigation bar, in dp.</summary>
    public const float LabelBottomInsetDp = 6f;

    /// <summary>
    /// Dead zone around the screen centre, in dp. When the menu sits inside this
    /// dead zone the direction degenerates to straight up.
    /// </summary>
    public const float DirectionDeadZoneDp = 2f;

    /// <summary>
    /// Computes the radial menu layout for a given screen size.
    /// </summary>
    /// <param name="width">Width of the overlay window, in pixels.</param>
    /// <param name="height">Height of the overlay window, in pixels.</param>
    /// <param name="anchorX">Anchor (the pet) X position, in pixels.</param>
    /// <param name="anchorY">Anchor (the pet) Y position, in pixels.</param>
    /// <param name="scale">
    /// The dpi scale factor; <c>1.0</c> means "1dp == 1px".
    /// </param>
    /// <param name="statusBarTop">
    /// Height of the status bar / top work-area inset, in pixels. Android reads
    /// this from the system; Windows passes the top of
    /// <c>SystemParameters.WorkArea</c>.
    /// </param>
    /// <param name="navBarHeight">
    /// Height of the navigation bar / bottom work-area inset, in pixels.
    /// </param>
    /// <returns>The computed layout.</returns>
    public static RadialLayoutResult Compute(
        int width,
        int height,
        float anchorX,
        float anchorY,
        float scale,
        int statusBarTop = 0,
        int navBarHeight = 0)
    {
        var buttonRadius = ButtonRadiusDp * scale;
        var orbitRadius = OrbitRadiusDp * scale;
        var margin = MarginDp * scale;

        // The menu centre must stay far enough from the edges for the whole
        // orbit (plus the button radius and the margin) to fit.
        var minX = orbitRadius + buttonRadius + margin;
        var maxX = (float)width - orbitRadius - buttonRadius - margin;
        var minY = (float)statusBarTop + orbitRadius + buttonRadius + margin;
        var maxY = (float)height - navBarHeight - orbitRadius - buttonRadius - margin;

        // A screen that is too small for the safe area falls back to the centre.
        var menuCenterX = maxX >= minX ? Math.Clamp(anchorX, minX, maxX) : width / 2f;
        var menuCenterY = maxY >= minY ? Math.Clamp(anchorY, minY, maxY) : height / 2f;

        // The fan opens towards the screen centre.
        var direction = (float)Math.Atan2(
            (double)(height / 2f - menuCenterY),
            (double)(width / 2f - menuCenterX));

        // When the menu sits (almost) exactly on the screen centre the direction
        // vector degenerates to zero, so the fan points straight up instead.
        var deadZone = DirectionDeadZoneDp * scale;
        if (Math.Abs(menuCenterX - width / 2f) < deadZone
            && Math.Abs(menuCenterY - height / 2f) < deadZone)
        {
            direction = -(float)Math.PI / 2f;
        }

        // Place the six buttons on the orbit first, then move the whole fan
        // into the safe area. Clamping each button individually pushed them
        // on top of each other near the screen edges, so the circles
        // overlapped and their labels became unreadable.
        var rawX = new float[ButtonCount];
        var rawY = new float[ButtonCount];
        var angles = new float[ButtonCount];
        var minRawX = float.MaxValue;
        var maxRawX = -float.MaxValue;
        var minRawY = float.MaxValue;
        var maxRawY = -float.MaxValue;
        for (var index = 0; index < ButtonCount; index++)
        {
            var angle = direction + (index - 2.5f) * ((float)Math.PI / 5f);
            angles[index] = angle;
            rawX[index] = menuCenterX + Cos(angle) * orbitRadius;
            rawY[index] = menuCenterY + Sin(angle) * orbitRadius;
            minRawX = Math.Min(minRawX, rawX[index]);
            maxRawX = Math.Max(maxRawX, rawX[index]);
            minRawY = Math.Min(minRawY, rawY[index]);
            maxRawY = Math.Max(maxRawY, rawY[index]);
        }

        var leftLimit = margin + buttonRadius;
        var rightLimit = (float)width - margin - buttonRadius;
        var topLimit = (float)statusBarTop + margin + buttonRadius;
        var bottomLimit = (float)height - navBarHeight - margin - buttonRadius;

        // Only one side is corrected per axis, exactly like the Kotlin original:
        // when the fan is wider than the safe area the near edge wins and the
        // opposite side is allowed to overflow.
        var shiftX = 0f;
        var shiftY = 0f;
        if (minRawX < leftLimit)
        {
            shiftX = leftLimit - minRawX;
        }
        else if (maxRawX > rightLimit)
        {
            shiftX = rightLimit - maxRawX;
        }
        if (minRawY < topLimit)
        {
            shiftY = topLimit - minRawY;
        }
        else if (maxRawY > bottomLimit)
        {
            shiftY = bottomLimit - maxRawY;
        }

        menuCenterX += shiftX;
        menuCenterY += shiftY;

        var buttons = new RadialButtonLayout[ButtonCount];
        for (var index = 0; index < ButtonCount; index++)
        {
            var buttonX = rawX[index] + shiftX;
            var buttonY = rawY[index] + shiftY;
            var labelY = Math.Min(
                buttonY + buttonRadius + LabelGapDp * scale,
                (float)(height - navBarHeight) - LabelBottomInsetDp * scale);
            buttons[index] = new RadialButtonLayout(buttonX, buttonY, angles[index], labelY);
        }

        return new RadialLayoutResult(
            menuCenterX,
            menuCenterY,
            direction,
            shiftX,
            shiftY,
            buttonRadius,
            orbitRadius,
            margin,
            buttons);
    }

    // Kotlin's kotlin.math.cos/sin for a Float argument compute in Double
    // precision and round the result back to Float. MathF.Cos/MathF.Sin would
    // compute in single precision and can differ in the last ulp, so the
    // double-then-round path is reproduced here to keep the geometry
    // bit-identical to the Android build.
    private static float Cos(float x) => (float)Math.Cos(x);

    private static float Sin(float x) => (float)Math.Sin(x);
}

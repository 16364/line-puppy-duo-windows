using LinePuppyDuo.Core.Interaction;
using LinePuppyDuo.Core.Model;
using SkiaSharp;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// One entry of the radial menu: the action it stands for, its icon and its
/// label.
/// </summary>
/// <param name="Index">
/// Position on the orbit, <c>0..<see cref="RadialMenuStyle.ItemCount"/>-1. The
/// button a user lands on is <c>RadialLayoutResult.Buttons[Index]</c>.
/// </param>
/// <param name="Icon">The glyph drawn inside the button.</param>
/// <param name="Label">The text drawn under the button.</param>
public readonly record struct RadialMenuItem(int Index, string Icon, string Label);

/// <summary>
/// The palette and measurements of the radial menu.
/// </summary>
/// <remarks>
/// The Kotlin original keeps these inside <c>RadialMenuView</c>; they are pulled
/// out here so the renderer and the overlay host agree on the numbers without
/// either one duplicating them.
/// </remarks>
public static class RadialMenuStyle
{
    /// <summary>Number of buttons. Same as <see cref="RadialLayout.ButtonCount"/>.</summary>
    public const int ItemCount = RadialLayout.ButtonCount;

    /// <summary>The full-screen scrim, <c>0x33000000</c> as in the Kotlin view.</summary>
    public const uint Scrim = 0x33000000;

    /// <summary>Radius of the anchor dot, in dp.</summary>
    public const float AnchorRadiusDp = 5f;

    /// <summary>Outline colour of the buttons, as 0xAARRGGBB.</summary>
    public const uint Ink = 0xFF1E1E1E;

    /// <summary>Fill of the buttons, as 0xAARRGGBB.</summary>
    public const uint ButtonPaper = 0xFFFFFFFF;

    /// <summary>Fill of a button while it is held down, as 0xAARRGGBB.</summary>
    public const uint ButtonPressed = 0xFFFFE3EC;

    /// <summary>Colour of the labels, <c>0xFF4A4540</c> as in the Kotlin view.</summary>
    public const uint Label = 0xFF4A4540;

    /// <summary>Stroke width of the button outline, in dp.</summary>
    public const float StrokeWidthDp = 2.5f;

    /// <summary>Icon size, in dp.</summary>
    public const float IconSizeDp = 18f;

    /// <summary>Label size, in dp.</summary>
    public const float LabelSizeDp = 11f;

    /// <summary>
    /// Extra hit radius on top of the button radius, in dp - the 8dp tolerance
    /// the Kotlin <c>findButton</c> applies.
    /// </summary>
    public const float HitToleranceDp = 8f;

    /// <summary>
    /// The six entries, in the order of the Kotlin <c>MenuAction</c> enum:
    /// Chat, SwitchPartner, Feed, Pat, Sleep, Collapse.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The icons are Han characters, which is what the Kotlin view actually
    /// draws (<c>arrayOf("聊", "换", "喂", "摸", "睡", "收")</c>). Emoji were tried
    /// first and rejected: SkiaSharp 2.88 on Windows cannot rasterise the colour
    /// COLR/CBDT glyphs of Segoe UI Emoji, so 💬 🔄 🍖 ✋ 💤 📌 all came out as
    /// tofu boxes or blank buttons. The Han glyphs come from the CJK face, paint
    /// in the same ink as the outline, and need no third font.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<RadialMenuItem> Items { get; } = new[]
    {
        new RadialMenuItem(0, "聊", "聊天"),
        new RadialMenuItem(1, "换", "换伙伴"),
        new RadialMenuItem(2, "喂", "喂食"),
        new RadialMenuItem(3, "摸", "摸摸头"),
        new RadialMenuItem(4, "睡", "睡觉"),
        new RadialMenuItem(5, "收", "收起"),
    };
}

/// <summary>
/// Rasterises the radial quick menu with SkiaSharp.
/// </summary>
/// <remarks>
/// <para>This is the Windows counterpart of <c>RadialMenuView.onDraw()</c> in
/// <c>app/src/main/java/com/linepuppy/app/ui/overlay/RadialMenuOverlay.kt</c>.
/// The draw order is the same:</para>
/// <list type="number">
/// <item><description>the full-screen scrim;</description></item>
/// <item><description>
/// a small anchor dot in the character's body colour, which keeps the menu
/// visually tied to the pet even when the orbit is pushed inward near a screen
/// edge;
/// </description></item>
/// <item><description>six paper buttons, each with a bold icon and a label
/// baseline below it.</description></item>
/// </list>
/// <para>
/// Every position comes from <see cref="RadialLayoutResult"/>; this class only
/// feeds it to Skia.
/// </para>
/// </remarks>
public sealed class RadialMenuRenderer
{
    /// <summary>
    /// Draws the whole menu.
    /// </summary>
    /// <param name="canvas">Target canvas, sized to the overlay window.</param>
    /// <param name="width">Width of the overlay window, in pixels.</param>
    /// <param name="height">Height of the overlay window, in pixels.</param>
    /// <param name="layout">The computed layout.</param>
    /// <param name="anchorX">
    /// Anchor X, in window pixels - where the anchor dot is drawn.
    /// </param>
    /// <param name="anchorY">Anchor Y, in window pixels.</param>
    /// <param name="character">The character whose body colour the dot uses.</param>
    /// <param name="pressedIndex">Index of the held button, or -1 for none.</param>
    /// <param name="scale">The dpi scale factor; <c>1.0</c> means "1dp == 1px".</param>
    public void Draw(
        SKCanvas canvas,
        int width,
        int height,
        RadialLayoutResult layout,
        float anchorX,
        float anchorY,
        PuppyCharacter character,
        int pressedIndex,
        float scale)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(layout);

        var strokeWidth = RadialMenuStyle.StrokeWidthDp * scale;

        // 1. The scrim that dims everything behind the menu.
        using (var scrimPaint = new SKPaint
        {
            Color = BubbleRenderer.ToColor(RadialMenuStyle.Scrim),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        })
        {
            canvas.DrawRect(new SKRect(0, 0, width, height), scrimPaint);
        }

        using var inkPaint = new SKPaint
        {
            Color = BubbleRenderer.ToColor(RadialMenuStyle.Ink),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
        };

        // 2. The anchor dot, in the character's body colour.
        var anchorRadius = RadialMenuStyle.AnchorRadiusDp * scale;
        using (var dotPaint = new SKPaint
        {
            Color = BubbleRenderer.ToColor(PuppyCharacterInfo.BodyColor(character)),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        })
        {
            canvas.DrawCircle(anchorX, anchorY, anchorRadius, dotPaint);
        }

        canvas.DrawCircle(anchorX, anchorY, anchorRadius, inkPaint);

        // 3. The buttons.
        using var fillPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };

        var iconSize = RadialMenuStyle.IconSizeDp * scale;
        using var iconPaint = OverlayText.CreatePaint(
            OverlayText.Bold,
            iconSize,
            BubbleRenderer.ToColor(RadialMenuStyle.Ink),
            SKTextAlign.Center);

        using var labelPaint = OverlayText.CreatePaint(
            OverlayText.Normal,
            RadialMenuStyle.LabelSizeDp * scale,
            BubbleRenderer.ToColor(RadialMenuStyle.Label),
            SKTextAlign.Center);

        var items = RadialMenuStyle.Items;
        for (var index = 0; index < layout.Buttons.Count && index < items.Count; index++)
        {
            var button = layout.Buttons[index];

            fillPaint.Color = BubbleRenderer.ToColor(
                index == pressedIndex ? RadialMenuStyle.ButtonPressed : RadialMenuStyle.ButtonPaper);

            canvas.DrawCircle(button.CenterX, button.CenterY, layout.ButtonRadius, fillPaint);
            canvas.DrawCircle(button.CenterX, button.CenterY, layout.ButtonRadius, inkPaint);

            // The Kotlin view offsets the icon by `textSize / 3` so the glyph's
            // visual centre sits on the button centre rather than its baseline.
            OverlayText.Draw(
                canvas,
                items[index].Icon,
                button.CenterX,
                button.CenterY + (iconSize / 3f),
                iconPaint,
                OverlayText.Bold);

            var label = PlaceLabel(layout, index, labelPaint, width, height);
            OverlayText.Draw(
                canvas,
                items[index].Label,
                label.CenterX,
                label.BaselineY,
                labelPaint,
                OverlayText.Normal);
        }
    }

    /// <summary>
    /// Returns the baseline to draw a button's label at.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="RadialLayout"/> gives each label one shared treatment:
    /// <c>buttonY + buttonRadius + LabelGapDp</c> (15dp), i.e. straight below its
    /// button, clamped only so it does not fall behind the navigation bar. That
    /// is what the Android view does, and on a phone the fan opens into a tall
    /// safe area, so the gap lands on empty space.
    /// </para>
    /// <para>
    /// On a desktop the fan is centred on the pet and can open in any direction.
    /// A straight-below label is then painted across the circle beneath it: the
    /// 15dp gap plus an 11dp label is less than the 26dp button radius, so two
    /// neighbouring buttons on the same side always collide.
    /// </para>
    /// <para>
    /// The layout module is a ported 1:1 unit that must not change, so the
    /// collision is resolved at paint time: each label is placed just outside the
    /// <em>whole</em> fan, along the radius its button sits on. Every label then
    /// occupies its own angular slice, which is collision-free by construction
    /// and keeps the labels reading as part of the fan.
    /// </para>
    /// </remarks>
    /// <param name="layout">The computed layout.</param>
    /// <param name="index">The button the label belongs to.</param>
    /// <param name="paint">The label paint, used for its font metrics.</param>
    /// <param name="width">Width of the overlay window, in pixels.</param>
    /// <param name="height">Height of the overlay window, in pixels.</param>
    /// <returns>The label's centre and baseline, in window pixels.</returns>
    public static (float CenterX, float BaselineY) PlaceLabel(
        RadialLayoutResult layout,
        int index,
        SKPaint paint,
        int width,
        int height)
    {
        if (index < 0 || index >= layout.Buttons.Count || index >= RadialMenuStyle.Items.Count)
        {
            // An out of range index is a programming error, not a reason to
            // take the whole process down with an IndexOutOfRangeException.
            return (width / 2f, height / 2f);
        }

        var button = layout.Buttons[index];
        var metrics = paint.FontMetrics;

        // Sit each label just outside the whole fan. The orbit plus the button
        // radius puts it clear of every circle; the extra gap leaves room for the
        // label's own glyph box, and the wide labels on the fan's edges get
        // pushed a little further so their outer end cannot reach a neighbour.
        var textHalfWidth = OverlayText.MeasureText(
            RadialMenuStyle.Items[index].Label, paint, OverlayText.Normal) / 2f;
        var radius = layout.OrbitRadius + layout.ButtonRadius + 12f + (textHalfWidth / 2f);
        var centerX = layout.MenuCenterX + ((float)Math.Cos(button.Angle) * radius);
        var centerY = layout.MenuCenterY + ((float)Math.Sin(button.Angle) * radius);

        // The glyph box is [baseline + ascent, baseline + descent]; centre that
        // box on the label point.
        var baseline = centerY + ((metrics.Ascent + metrics.Descent) / 2f);

        const float edgePad = 2f;

        // Keep the label inside the window on both axes. The upper bound can
        // fall below the lower one when the window is narrower than the label
        // itself - Math.Clamp throws for min > max, and that exception would
        // escape into the render loop.
        var minX = textHalfWidth + edgePad;
        var maxX = width - textHalfWidth - edgePad;
        centerX = minX <= maxX ? Math.Clamp(centerX, minX, maxX) : width / 2f;

        var top = baseline + metrics.Ascent;
        var bottom = baseline + metrics.Descent;
        if (bottom > height - edgePad)
        {
            baseline -= bottom - (height - edgePad);
        }

        if (baseline + metrics.Ascent < edgePad)
        {
            baseline += edgePad - (baseline + metrics.Ascent);
        }

        return (centerX, baseline);
    }

    /// <summary>
    /// Finds the button under a pointer position.
    /// </summary>
    /// <remarks>
    /// The Kotlin original uses <c>hypot(dx, dy) &lt;= buttonRadius + 8dp</c>,
    /// which is a deliberate 8dp thumb tolerance on top of the visual circle.
    /// </remarks>
    /// <param name="layout">The computed layout.</param>
    /// <param name="x">Pointer X, in window pixels.</param>
    /// <param name="y">Pointer Y, in window pixels.</param>
    /// <param name="scale">The dpi scale factor; <c>1.0</c> means "1dp == 1px".</param>
    /// <returns>The index of the hit button, or <c>-1</c>.</returns>
    public static int HitTest(RadialLayoutResult layout, float x, float y, float scale)
    {
        ArgumentNullException.ThrowIfNull(layout);

        var limit = layout.ButtonRadius + (RadialMenuStyle.HitToleranceDp * scale);
        for (var index = 0; index < layout.Buttons.Count; index++)
        {
            var button = layout.Buttons[index];
            var dx = x - button.CenterX;
            var dy = y - button.CenterY;

            // Two passes on purpose: the squared comparison keeps the common
            // "far away" case cheap and avoids a square root per button.
            if ((dx * dx) + (dy * dy) <= limit * limit)
            {
                return index;
            }
        }

        return -1;
    }
}

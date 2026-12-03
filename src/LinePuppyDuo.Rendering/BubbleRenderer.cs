using LinePuppyDuo.Core.Interaction;
using SkiaSharp;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// The ink and paper of the speech bubble, as confirmed by the hand-drawn
/// sticker references.
/// </summary>
/// <remarks>
/// The Kotlin original declares these inside <c>SpeechBubbleView</c>
/// (<c>INK = 0xFF1E1E1E</c>, white paper, <c>2.5dp</c> outline). They live in
/// their own type here so the renderer stays free of magic numbers.
/// </remarks>
public static class BubbleStyle
{
    /// <summary>Colour of every line the bubble draws, as 0xAARRGGBB.</summary>
    public const uint Ink = 0xFF1E1E1E;

    /// <summary>Fill colour of the bubble paper, as 0xAARRGGBB.</summary>
    public const uint Paper = 0xFFFFFFFF;

    /// <summary>Size of the bubble text, in dp.</summary>
    public const float FontSizeDp = 14f;

    /// <summary>
    /// Line spacing multiplier: the Kotlin view calls
    /// <c>setLineSpacing(0f, 1.15f)</c>, so one line advances by 1.15x the
    /// font's natural line height.
    /// </summary>
    public const float LineSpacingMultiplier = 1.15f;

    /// <summary>The typewriter cursor appended while text is still arriving.</summary>
    public const string Cursor = "▍";
}

/// <summary>
/// One line of bubble text together with where its baseline sits.
/// </summary>
/// <param name="Text">The line's text.</param>
/// <param name="BaselineY">
/// Y of the line's baseline, in pixels, relative to the bubble's top-left
/// corner.
/// </param>
public readonly record struct BubbleTextLine(string Text, float BaselineY);

/// <summary>
/// Rasterises the speech bubble with SkiaSharp.
/// </summary>
/// <remarks>
/// <para>This is the Windows counterpart of the <c>BubbleDrawable.draw()</c>
/// inner class of
/// <c>app/src/main/java/com/linepuppy/app/ui/overlay/SpeechBubbleView.kt</c>.
/// The draw order is identical, and it matters:</para>
/// <list type="number">
/// <item><description>fill the rounded body;</description></item>
/// <item><description>fill the triangular tail on top of it;</description></item>
/// <item><description>stroke the body outline;</description></item>
/// <item><description>
/// <b>erase</b> the stretch of body outline where the tail opens into it - a
/// paper-coloured stroke as wide as the ink, which is what makes the tail and
/// the body join seamlessly;
/// </description></item>
/// <item><description>stroke the two slanted tail edges.</description></item>
/// </list>
/// <para>
/// The Kotlin code strokes all three edges of the closed tail path in one go
/// and lets the erase step above paint over the base edge. Here the base edge
/// is never stroked at all, which yields the same picture without depending on
/// the anti-aliased overpaint being exact.
/// </para>
/// <para>
/// Every geometry decision - the body rect, the corner radius, the tail centre
/// and the tail's clamping into the corner range - comes from
/// <see cref="BubbleLayout"/>; this class only feeds it to Skia.
/// </para>
/// </remarks>
public sealed class BubbleRenderer
{
    // ---- Measurement -----------------------------------------------------

    /// <summary>
    /// Creates the paint the bubble text is measured and drawn with.
    /// </summary>
    /// <remarks>
    /// The Kotlin view leaves the face at the platform default. On Windows that
    /// is Segoe UI, which has no CJK glyphs and - unlike Android's text stack -
    /// gets no automatic fallback from Skia, so the paint is paired with
    /// <see cref="Faces"/> and every measure/draw goes through
    /// <see cref="OverlayText"/>.
    /// </remarks>
    /// <param name="fontSizePx">The text size, in pixels.</param>
    /// <returns>The paint, pre-configured for bubble text.</returns>
    public static SKPaint CreateTextPaint(float fontSizePx)
    {
        return OverlayText.CreatePaint(
            Faces,
            fontSizePx,
            ToColor(BubbleStyle.Ink),
            SKTextAlign.Center);
    }

    /// <summary>The typeface set the bubble text is drawn with.</summary>
    public static OverlayText.FaceSet Faces => OverlayText.Normal;

    /// <summary>
    /// Wraps <paramref name="text"/> so that no line is wider than
    /// <paramref name="maxWidth"/>.
    /// </summary>
    /// <remarks>
    /// Mirrors what the Android <c>TextView</c> does for this view (a
    /// <c>maxWidth</c> is set and the view is not single-line): greedy wrapping
    /// on spaces, breaking inside a word only when a single word is wider than
    /// the bubble. Chinese has no spaces, so a long CJK run is cut per
    /// character, which is also how the Android widget breaks it. Explicit
    /// newlines are honoured.
    /// </remarks>
    /// <param name="text">The text to wrap.</param>
    /// <param name="paint">The paint whose font metrics are used.</param>
    /// <param name="maxWidth">Maximum width of one line, in pixels.</param>
    /// <returns>The wrapped lines; never empty.</returns>
    public static IReadOnlyList<string> WrapLines(string text, SKPaint paint, float maxWidth)
    {
        ArgumentNullException.ThrowIfNull(paint);

        var lines = new List<string>();
        var normalized = (text ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

        foreach (var paragraph in normalized.Split('\n'))
        {
            WrapParagraph(paragraph, paint, maxWidth, lines);
        }

        if (lines.Count == 0)
        {
            lines.Add(string.Empty);
        }

        return lines;
    }

    /// <summary>
    /// Measures the widest line and the total height of a wrapped text block,
    /// with the bubble's comfortable line spacing applied.
    /// </summary>
    /// <param name="lines">The wrapped lines.</param>
    /// <param name="paint">The paint whose font metrics are used.</param>
    /// <param name="maxWidth">Maximum width of one line, in pixels.</param>
    /// <returns>The size of the text block, in pixels, rounded up.</returns>
    public static (int Width, int Height) MeasureText(
        IReadOnlyList<string> lines,
        SKPaint paint,
        float maxWidth)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(paint);

        var widest = 0f;
        foreach (var line in lines)
        {
            widest = Math.Max(widest, OverlayText.MeasureText(line, paint, Faces));
        }

        return (
            (int)Math.Ceiling(Math.Min(widest, maxWidth)),
            (int)Math.Ceiling(BlockHeight(lines.Count, paint)));
    }

    /// <summary>
    /// Lays the lines out inside a text block, centring them vertically the way
    /// the Android <c>TextView</c> would inside the bubble's asymmetric tail
    /// padding.
    /// </summary>
    /// <param name="lines">The wrapped lines.</param>
    /// <param name="paint">The paint whose font metrics are used.</param>
    /// <param name="blockHeight">Height of the text block, in pixels.</param>
    /// <param name="topInset">Top edge of the text block, in pixels.</param>
    /// <returns>Where to draw the baseline of each line.</returns>
    public static IReadOnlyList<BubbleTextLine> LayoutLines(
        IReadOnlyList<string> lines,
        SKPaint paint,
        float blockHeight,
        float topInset)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(paint);

        var metrics = paint.FontMetrics;
        var natural = metrics.Descent - metrics.Ascent;
        var advance = natural * BubbleStyle.LineSpacingMultiplier;
        var naturalBlock = BlockHeight(lines.Count, paint);

        var top = topInset + Math.Max(0f, (blockHeight - naturalBlock) / 2f);

        var result = new List<BubbleTextLine>(lines.Count);
        for (var index = 0; index < lines.Count; index++)
        {
            // The first line's baseline sits `-Ascent` below the top of the
            // block; every further line adds one 1.15x advance on top of that.
            result.Add(new BubbleTextLine(lines[index], top - metrics.Ascent));
            top += advance;
        }

        return result;
    }

    // ---- Painting --------------------------------------------------------

    /// <summary>
    /// Draws the bubble body, tail and outline.
    /// </summary>
    /// <param name="canvas">
    /// Target canvas; already cleared to transparent and sized to the bubble
    /// window.
    /// </param>
    /// <param name="width">Width of the bubble window, in pixels.</param>
    /// <param name="height">Height of the bubble window, in pixels.</param>
    /// <param name="tailAtTop">
    /// <c>true</c> when the bubble sits below the pet and the tail points up.
    /// </param>
    /// <param name="tailCenterX">
    /// Horizontal centre of the tail, in pixels, relative to the window's left
    /// edge - <see cref="BubbleLayoutResult.TailCenterX"/>.
    /// </param>
    /// <param name="scale">The dpi scale factor; <c>1.0</c> means "1dp == 1px".</param>
    /// <returns>
    /// The tail geometry that was drawn, or <c>null</c> when the window is too
    /// small to hold a body and a tail at once (the Android original skips
    /// drawing entirely in that case).
    /// </returns>
    public BubbleTailGeometry? DrawBubble(
        SKCanvas canvas,
        float width,
        float height,
        bool tailAtTop,
        float tailCenterX,
        float scale)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        var strokeWidth = BubbleLayout.StrokeWidthDp * scale;
        var radius = BubbleLayout.CornerRadiusDp * scale;

        var tail = BubbleLayout.ComputeTail(
            boundsLeft: 0f,
            boundsTop: 0f,
            boundsRight: width,
            boundsBottom: height,
            tailAtTop: tailAtTop,
            tailCenterX: tailCenterX,
            scale: scale);

        if (!tail.IsVisible)
        {
            return null;
        }

        // The same body rect the Kotlin drawable derives: inset by half a
        // stroke on the three plain edges, and by the whole tail height on the
        // edge the tail grows out of.
        var half = strokeWidth / 2f;
        var tailHeight = BubbleLayout.TailHeightDp * scale;
        var left = half;
        var right = width - half;
        var top = tailAtTop ? tailHeight : half;
        var bottom = tailAtTop ? height - half : height - tailHeight;
        var body = new SKRect(left, top, right, bottom);

        using var paperPaint = new SKPaint
        {
            Color = ToColor(BubbleStyle.Paper),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };

        using var inkPaint = new SKPaint
        {
            Color = ToColor(BubbleStyle.Ink),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
        };

        // 1. Body fill.
        canvas.DrawRoundRect(body, radius, radius, paperPaint);

        // 2. Tail fill, on top of the body, so the join is one solid shape.
        var baseY = tailAtTop ? body.Top : body.Bottom;
        using (var tailPath = new SKPath())
        {
            tailPath.MoveTo(tail.CenterX - tail.HalfWidth, baseY);
            tailPath.LineTo(tail.CenterX, tail.TipY);
            tailPath.LineTo(tail.CenterX + tail.HalfWidth, baseY);
            tailPath.Close();
            canvas.DrawPath(tailPath, paperPaint);
        }

        // 3. Body outline.
        canvas.DrawRoundRect(body, radius, radius, inkPaint);

        // 4. Erase the body outline where the tail opens into it - exactly the
        //    `eraser` stroke of the Kotlin original.
        using (var erasePaint = new SKPaint
        {
            Color = ToColor(BubbleStyle.Paper),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            StrokeCap = SKStrokeCap.Round,
        })
        {
            canvas.DrawLine(
                tail.CenterX - tail.HalfWidth,
                baseY,
                tail.CenterX + tail.HalfWidth,
                baseY,
                erasePaint);
        }

        // 5. The two slanted tail edges, stroked one at a time so the base edge
        //    where the tail opens into the body is never inked.
        canvas.DrawLine(tail.CenterX - tail.HalfWidth, baseY, tail.CenterX, tail.TipY, inkPaint);
        canvas.DrawLine(tail.CenterX, tail.TipY, tail.CenterX + tail.HalfWidth, baseY, inkPaint);

        return tail;
    }

    /// <summary>
    /// Draws the laid-out text lines centred inside the bubble's padding box.
    /// </summary>
    /// <param name="canvas">Target canvas.</param>
    /// <param name="lines">Where to draw each line, from <see cref="LayoutLines"/>.</param>
    /// <param name="paint">
    /// The text paint, which must already use <see cref="SKTextAlign.Center"/>.
    /// </param>
    /// <param name="centerX">Horizontal centre of the text block, in pixels.</param>
    public static void DrawText(
        SKCanvas canvas,
        IReadOnlyList<BubbleTextLine> lines,
        SKPaint paint,
        float centerX)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(paint);

        foreach (var line in lines)
        {
            if (line.Text.Length == 0)
            {
                continue;
            }

            // Each line is drawn through OverlayText so CJK runs use a face that
            // actually has the glyphs; the paint's centre alignment still applies
            // to the whole line, not to each run.
            OverlayText.Draw(canvas, line.Text, centerX, line.BaselineY, paint, Faces);
        }
    }

    /// <summary>Converts a packed <c>0xAARRGGBB</c> colour to an <see cref="SKColor"/>.</summary>
    /// <param name="argb">The packed colour.</param>
    public static SKColor ToColor(uint argb) => new(
        (byte)((argb >> 16) & 0xFF),
        (byte)((argb >> 8) & 0xFF),
        (byte)(argb & 0xFF),
        (byte)((argb >> 24) & 0xFF));

    // ---- Internals -------------------------------------------------------

    private static float BlockHeight(int lineCount, SKPaint paint)
    {
        if (lineCount <= 0)
        {
            return 0f;
        }

        var metrics = paint.FontMetrics;
        var natural = metrics.Descent - metrics.Ascent;
        var advance = natural * BubbleStyle.LineSpacingMultiplier;

        // The last line contributes its glyph height, not a full advance.
        return (advance * (lineCount - 1)) + natural;
    }

    private static void WrapParagraph(
        string paragraph,
        SKPaint paint,
        float maxWidth,
        List<string> lines)
    {
        if (paragraph.Length == 0)
        {
            lines.Add(string.Empty);
            return;
        }

        var current = new System.Text.StringBuilder();
        var index = 0;
        while (index < paragraph.Length)
        {
            var tokenEnd = FindTokenEnd(paragraph, index);
            var token = paragraph.AsSpan(index, tokenEnd - index).Trim().ToString();
            index = tokenEnd;

            if (token.Length == 0)
            {
                continue;
            }

            var candidate = current.Length == 0 ? token : $"{current} {token}";
            var candidateWidth = OverlayText.MeasureText(candidate, paint, Faces);

            if (candidateWidth <= maxWidth)
            {
                current.Clear();
                current.Append(candidate);
                continue;
            }

            if (current.Length > 0)
            {
                lines.Add(current.ToString());
                current.Clear();
            }

            // A lone token that still does not fit has to be cut, otherwise it
            // would spill out of the paper.
            if (OverlayText.MeasureText(token, paint, Faces) > maxWidth)
            {
                SplitOverlongToken(token, paint, maxWidth, lines, current);
            }
            else
            {
                current.Append(token);
            }
        }

        lines.Add(current.ToString());
    }

    private static void SplitOverlongToken(
        string token,
        SKPaint paint,
        float maxWidth,
        List<string> lines,
        System.Text.StringBuilder current)
    {
        var start = 0;
        while (start < token.Length)
        {
            var length = 0;
            while (start + length < token.Length
                   && OverlayText.MeasureText(token.Substring(start, length + 1), paint, Faces) <= maxWidth)
            {
                length++;
            }

            // Always make progress, even when one glyph alone is too wide.
            length = Math.Max(1, length);

            var chunk = token.Substring(start, length);
            start += length;

            if (start < token.Length)
            {
                lines.Add(chunk);
            }
            else
            {
                current.Clear();
                current.Append(chunk);
            }
        }
    }

    /// <summary>
    /// Returns the index just past the next token: a run of non-space
    /// characters plus the spaces that follow it.
    /// </summary>
    private static int FindTokenEnd(string text, int start)
    {
        var index = start;
        while (index < text.Length && char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        while (index < text.Length && !char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        while (index < text.Length && char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        return index;
    }
}

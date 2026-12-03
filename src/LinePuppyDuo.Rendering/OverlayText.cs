using SkiaSharp;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// Text measurement and drawing for the overlay windows, with a working CJK
/// fallback chain.
/// </summary>
/// <remarks>
/// <para><b>Why this exists.</b> SkiaSharp's <c>SKTypeface.FromFamilyName</c> does
/// <em>not</em> fall back to another face when the requested one lacks a glyph:
/// asking "Segoe UI" for <c>聊天</c> yields the .notdef tofu box for every
/// character. Android's <c>TextView</c> sits on Minikin and PHPicker, which do
/// fall back, so the Kotlin original "just works" while a naive port renders
/// nothing but boxes.</para>
///
/// <para>
/// The fix is to pick the face per run of text: the Latin face is tried first,
/// and any character it cannot render is handed to the first CJK face that can.
/// The same split is used for measuring and for drawing, which is what keeps
/// the wrapped line widths and the painted glyphs consistent.
/// </para>
///
/// <para>
/// The faces are looked up by name rather than by installing a custom font
/// manager, because the overlay must use the fonts the user already has and
/// must not add a dependency to the port.
/// </para>
/// </remarks>
public static class OverlayText
{
    /// <summary>The Latin face, used for digits, punctuation and the emoji-free UI.</summary>
    private const string LatinFamily = "Segoe UI";

    /// <summary>
    /// Fallback faces, most preferred first.
    /// </summary>
    /// <remarks>
    /// Only faces that SkiaSharp can actually rasterise are worth listing.
    /// Notably absent is "Segoe UI Emoji": <c>ContainsGlyphs</c> reports its
    /// colour emoji as present, but SkiaSharp 2.88 on Windows draws the COLR/CBDT
    /// glyphs as blank or degenerate boxes, so anything routed there would
    /// silently disappear. That is why the radial menu's icons are Han
    /// characters (see <see cref="RadialMenuStyle.Items"/>) and why the list
    /// below is CJK-only.
    /// </remarks>
    private static readonly string[] FallbackFamilies =
    {
        "Microsoft YaHei UI",
        "Microsoft YaHei",
        "DengXian",
        "SimHei",
        "SimSun",
        "Noto Sans CJK SC",
        "Source Han Sans SC",
        "MS Gothic",
    };

    private static readonly Lazy<FaceSet> CachedFaces = new(
        () => CreateFaceSet(),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// The set of typefaces for one weight, plus what each can render.
    /// </summary>
    /// <param name="Latin">The Latin face; never <c>null</c>.</param>
    /// <param name="Fallbacks">The fallback faces, most preferred first; may be empty.</param>
    /// <param name="Weight">The weight the set was built for.</param>
    public sealed record FaceSet(SKTypeface Latin, IReadOnlyList<SKTypeface> Fallbacks, SKFontStyleWeight Weight)
    {
        /// <summary>
        /// Picks the face that can render <paramref name="character"/>: the Latin
        /// face when it has the glyph, otherwise the first fallback face that
        /// does, otherwise the Latin face (the .notdef box) as a last resort.
        /// </summary>
        /// <param name="character">The character to render.</param>
        /// <returns>The typeface to use for that character.</returns>
        public SKTypeface Resolve(char character)
        {
            if (Latin.ContainsGlyphs(character.ToString()))
            {
                return Latin;
            }

            foreach (var face in Fallbacks)
            {
                if (face.ContainsGlyphs(character.ToString()))
                {
                    return face;
                }
            }

            return Latin;
        }
    }

    /// <summary>The normal-weight face set.</summary>
    public static FaceSet Normal => CachedFaces.Value;

    /// <summary>The bold face set, for the menu icons.</summary>
    public static FaceSet Bold { get; } = CreateFaceSet(SKFontStyleWeight.Bold);

    /// <summary>
    /// Creates a paint that measures and draws with the given face set. The caller
    /// owns the paint and must dispose it.
    /// </summary>
    /// <param name="faces">The face set to use.</param>
    /// <param name="textSizePx">The em size, in pixels.</param>
    /// <param name="color">The ink colour.</param>
    /// <param name="align">The horizontal alignment.</param>
    /// <returns>A configured paint.</returns>
    public static SKPaint CreatePaint(FaceSet faces, float textSizePx, SKColor color, SKTextAlign align)
    {
        ArgumentNullException.ThrowIfNull(faces);

        return new SKPaint
        {
            Color = color,
            IsAntialias = true,
            TextSize = textSizePx,
            TextAlign = align,
            Typeface = faces.Latin,
            SubpixelText = true,
        };
    }

    /// <summary>
    /// Measures a string the way <see cref="Draw"/> paints it: each run is
    /// measured with the face that will draw it, and the runs are summed.
    /// </summary>
    /// <param name="text">The text to measure.</param>
    /// <param name="paint">A paint from <see cref="CreatePaint"/>.</param>
    /// <param name="faces">The face set the paint uses.</param>
    /// <returns>The advance width, in pixels.</returns>
    public static float MeasureText(string text, SKPaint paint, FaceSet faces)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(faces);

        if (string.IsNullOrEmpty(text))
        {
            return 0f;
        }

        var width = 0f;
        foreach (var (run, face) in SplitRuns(text, faces))
        {
            var original = paint.Typeface;
            paint.Typeface = face;
            width += paint.MeasureText(run);
            paint.Typeface = original;
        }

        return width;
    }

    /// <summary>
    /// Draws a string at <paramref name="x"/>, picking the face per run so CJK
    /// characters never come out as tofu boxes.
    /// </summary>
    /// <param name="canvas">The target canvas.</param>
    /// <param name="text">The text to draw.</param>
    /// <param name="x">
    /// The anchor X. For <see cref="SKTextAlign.Left"/> this is the left edge;
    /// for <see cref="SKTextAlign.Center"/> it is the centre of the whole string.
    /// </param>
    /// <param name="baselineY">The baseline Y.</param>
    /// <param name="paint">A paint from <see cref="CreatePaint"/>.</param>
    /// <param name="faces">The face set the paint uses.</param>
    public static void Draw(
        SKCanvas canvas,
        string text,
        float x,
        float baselineY,
        SKPaint paint,
        FaceSet faces)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(faces);

        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var runs = SplitRuns(text, faces);
        var total = 0f;
        foreach (var (run, face) in runs)
        {
            var original = paint.Typeface;
            paint.Typeface = face;
            total += paint.MeasureText(run);
            paint.Typeface = original;
        }

        var cursor = paint.TextAlign switch
        {
            SKTextAlign.Center => x - (total / 2f),
            SKTextAlign.Right => x - total,
            _ => x,
        };

        foreach (var (run, face) in runs)
        {
            // Each run is drawn left-aligned at its own cursor; using the paint's
            // own alignment would re-centre every run around the same point.
            var align = paint.TextAlign;
            paint.TextAlign = SKTextAlign.Left;
            paint.Typeface = face;
            canvas.DrawText(run, cursor, baselineY, paint);
            cursor += paint.MeasureText(run);
            paint.TextAlign = align;
            paint.Typeface = faces.Latin;
        }
    }

    /// <summary>
    /// Splits a string into runs that each fit one face.
    /// </summary>
    private static List<(string Text, SKTypeface Face)> SplitRuns(string text, FaceSet faces)
    {
        var runs = new List<(string Text, SKTypeface Face)>();
        var runStart = 0;
        var runFace = faces.Resolve(text[0]);

        for (var index = 1; index < text.Length; index++)
        {
            var face = faces.Resolve(text[index]);
            if (ReferenceEquals(face, runFace))
            {
                continue;
            }

            runs.Add((text.Substring(runStart, index - runStart), runFace));
            runStart = index;
            runFace = face;
        }

        runs.Add((text.Substring(runStart), runFace));
        return runs;
    }

    private static FaceSet CreateFaceSet() => CreateFaceSet(SKFontStyleWeight.Normal);

    private static FaceSet CreateFaceSet(SKFontStyleWeight weight)
    {
        // The main face must never be null: FaceSet.Resolve dereferences it for
        // every single character. A font manager that fails to resolve the
        // family hands back a null face, and that would be a null reference
        // in the middle of the render loop.
        var latin = SKTypeface.FromFamilyName(
            LatinFamily,
            weight,
            SKFontStyleWidth.Normal,
            SKFontStyleSlant.Upright) ?? SKTypeface.Default;

        var fallbacks = new List<SKTypeface>();
        foreach (var family in FallbackFamilies)
        {
            var face = SKTypeface.FromFamilyName(
                family,
                weight,
                SKFontStyleWidth.Normal,
                SKFontStyleSlant.Upright);

            // FromFamilyName hands back a default face (Segoe UI) when the family
            // is missing, so anything that did not actually resolve is skipped -
            // otherwise a missing font would be "found" under the wrong name.
            if (face is null || string.Equals(face.FamilyName, LatinFamily, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Keep only the faces that can render the Han characters the overlay
            // actually draws.
            if (face.ContainsGlyphs("聊天"))
            {
                fallbacks.Add(face);
            }
        }

        return new FaceSet(latin, fallbacks, weight);
    }
}

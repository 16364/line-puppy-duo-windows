namespace LinePuppyDuo.Core.Animation;

/// <summary>The kind of command in a <see cref="PathSegment"/>.</summary>
public enum PathSegmentKind
{
    /// <summary>Move to a point (the path's starting point).</summary>
    MoveTo = 0,

    /// <summary>Cubic bezier: two control points plus an end point.</summary>
    CubicTo = 1,

    /// <summary>Quadratic bezier: one control point plus an end point.</summary>
    QuadTo = 2,

    /// <summary>Closes the path.</summary>
    Close = 3,
}

/// <summary>
/// One command of a particle outline, in the particle's own local space
/// (the shape is later translated / rotated / scaled by the renderer).
/// </summary>
public readonly struct PathSegment
{
    /// <summary>Which command this is.</summary>
    public readonly PathSegmentKind Kind;

    /// <summary>First control point x (or the end point x for <see cref="PathSegmentKind.MoveTo"/>).</summary>
    public readonly float X1;

    /// <summary>First control point y (or the end point y for <see cref="PathSegmentKind.MoveTo"/>).</summary>
    public readonly float Y1;

    /// <summary>Second control point x (cubic only).</summary>
    public readonly float X2;

    /// <summary>Second control point y (cubic only).</summary>
    public readonly float Y2;

    /// <summary>End point x.</summary>
    public readonly float X3;

    /// <summary>End point y.</summary>
    public readonly float Y3;

    private PathSegment(
        PathSegmentKind kind,
        float x1, float y1,
        float x2, float y2,
        float x3, float y3)
    {
        Kind = kind;
        X1 = x1;
        Y1 = y1;
        X2 = x2;
        Y2 = y2;
        X3 = x3;
        Y3 = y3;
    }

    /// <summary>A "move to" command.</summary>
    public static PathSegment MoveTo(float x, float y) =>
        new(PathSegmentKind.MoveTo, x, y, 0f, 0f, x, y);

    /// <summary>A cubic bezier command.</summary>
    public static PathSegment CubicTo(
        float x1, float y1,
        float x2, float y2,
        float x3, float y3) =>
        new(PathSegmentKind.CubicTo, x1, y1, x2, y2, x3, y3);

    /// <summary>A quadratic bezier command.</summary>
    public static PathSegment QuadTo(float x1, float y1, float x2, float y2) =>
        new(PathSegmentKind.QuadTo, x1, y1, 0f, 0f, x2, y2);

    /// <summary>A "close" command.</summary>
    public static PathSegment Close() =>
        new(PathSegmentKind.Close, 0f, 0f, 0f, 0f, 0f, 0f);
}

/// <summary>
/// The particle outlines, the fixed particle colours and the alpha / size
/// rules, ported 1:1 from <c>LinePuppyView.kt</c>.
///
/// This class only carries <em>data</em>; turning the data into pixels is the
/// rasteriser's job (on Android that was the <c>Path</c> + <c>Paint</c> pair,
/// here it will be an <c>SKPath</c>).
/// </summary>
public static class ParticleGeometry
{
    /// <summary>
    /// The heart outline: <c>moveTo(0, 3.8)</c> followed by five cubic
    /// segments and a close.
    /// </summary>
    public static IReadOnlyList<PathSegment> Heart { get; } = new[]
    {
        PathSegment.MoveTo(0f, 3.8f),
        PathSegment.CubicTo(-5.6f, -1.8f, -6.4f, -5.4f, -3.2f, -5.4f),
        PathSegment.CubicTo(-1.2f, -5.4f, 0f, -3.6f, 0f, -2.4f),
        PathSegment.CubicTo(0f, -3.6f, 1.2f, -5.4f, 3.2f, -5.4f),
        PathSegment.CubicTo(6.4f, -5.4f, 5.6f, -1.8f, 0f, 3.8f),
        PathSegment.Close(),
    };

    /// <summary>
    /// The four-point twinkle used by the jump / spin reactions:
    /// <c>moveTo(0, -5)</c> followed by four quadratic segments and a close.
    /// </summary>
    public static IReadOnlyList<PathSegment> Star { get; } = new[]
    {
        PathSegment.MoveTo(0f, -5f),
        PathSegment.QuadTo(.9f, -.9f, 5f, 0f),
        PathSegment.QuadTo(.9f, .9f, 0f, 5f),
        PathSegment.QuadTo(-.9f, .9f, -5f, 0f),
        PathSegment.QuadTo(-.9f, -.9f, 0f, -5f),
        PathSegment.Close(),
    };

    /// <summary>Heart colour for the Maltese (Kotlin <c>PuppyPalette.HEART</c>).</summary>
    public const uint HeartColorMaltese = 0xFFF4A9AE;

    /// <summary>
    /// Heart colour for the Golden Retriever (Kotlin <c>PuppyPalette.ROSE</c>).
    /// </summary>
    /// <remarks>
    /// In the Kotlin palette <c>HEART</c> and <c>ROSE</c> are the same value
    /// (both <c>0xFFF4A9AE</c>), so both breeds emit identically coloured
    /// hearts. Ported unchanged - see the notes in the migration report.
    /// </remarks>
    public const uint HeartColorGoldenRetriever = 0xFFF4A9AE;

    /// <summary>Star colour for the Maltese.</summary>
    public const uint StarColorMaltese = 0xFFF2D65C;

    /// <summary>Star colour for the Golden Retriever.</summary>
    public const uint StarColorGoldenRetriever = 0xFFF4A9AE;

    /// <summary>Music note colour.</summary>
    public const uint NoteColor = 0xFFE58FA2;

    /// <summary>"Z" colour.</summary>
    public const uint ZzzColor = 0xFF6F6A66;

    /// <summary>Smoke puff colour (white).</summary>
    public const uint SmokeColor = 0xFFFFFFFF;

    /// <summary>The glyph drawn for a <see cref="ParticleType.Note"/>.</summary>
    public const string NoteText = "♪";

    /// <summary>The glyph drawn for a <see cref="ParticleType.Zzz"/>.</summary>
    public const string ZzzText = "Z";

    /// <summary>
    /// Smoke particles fade out faster than the others: the Kotlin code uses
    /// <c>lifeRatio * 150</c> instead of <c>lifeRatio * 255</c>.
    /// </summary>
    public const float SmokeAlphaScale = 150f;

    /// <summary>The alpha scale used by every other particle type.</summary>
    public const float DefaultAlphaScale = 255f;

    /// <summary>
    /// How fast a <see cref="ParticleType.Star"/> spins, in degrees per second.
    /// The Kotlin renderer adds <c>timeSec * 120f</c> to the particle's own
    /// angle.
    /// </summary>
    public const float StarSpinDegreesPerSecond = 120f;

    /// <summary>
    /// The alpha of a particle, following the Kotlin rules:
    /// <c>(lifeRatio * 255).toInt()</c> for everything but smoke, which uses
    /// <c>(lifeRatio * 150).toInt()</c>.
    /// </summary>
    /// <param name="type">The particle type.</param>
    /// <param name="lifeRatio">Remaining life fraction, 0..1.</param>
    /// <returns>An alpha in 0..255.</returns>
    public static int AlphaFor(ParticleType type, float lifeRatio)
    {
        float ratio = lifeRatio < 0f ? 0f : lifeRatio > 1f ? 1f : lifeRatio;
        float scale = type == ParticleType.Smoke ? SmokeAlphaScale : DefaultAlphaScale;
        int alpha = (int)(ratio * scale);
        return alpha < 0 ? 0 : alpha > 255 ? 255 : alpha;
    }

    /// <summary>
    /// The colour of a particle for the given character.
    /// </summary>
    /// <param name="type">The particle type.</param>
    /// <param name="character">The character that emitted the particle.</param>
    /// <returns>An 0xAARRGGBB colour.</returns>
    public static uint ColorFor(ParticleType type, Model.PuppyCharacter character) => type switch
    {
        ParticleType.Heart => character == Model.PuppyCharacter.Maltese
            ? HeartColorMaltese
            : HeartColorGoldenRetriever,
        ParticleType.Star => character == Model.PuppyCharacter.Maltese
            ? StarColorMaltese
            : StarColorGoldenRetriever,
        ParticleType.Note => NoteColor,
        ParticleType.Zzz => ZzzColor,
        ParticleType.Smoke => SmokeColor,
        _ => SmokeColor,
    };

    /// <summary>
    /// The font size used for the text-like particles (note / Zzz), following
    /// the Kotlin rules.
    /// </summary>
    /// <param name="type">The particle type.</param>
    /// <param name="particle">The particle being drawn.</param>
    /// <returns>The text size in design units.</returns>
    public static float TextSizeFor(ParticleType type, Particle particle) => type switch
    {
        ParticleType.Note => 7f + particle.Size * 2f,
        ParticleType.Zzz => 7f + (1f - particle.LifeRatio) * 5f,
        _ => 0f,
    };

    /// <summary>
    /// The vertical offset the Kotlin renderer applies when drawing a text
    /// particle (<c>y + textSize / 3f</c>).
    /// </summary>
    /// <param name="type">The particle type.</param>
    /// <param name="particle">The particle being drawn.</param>
    /// <returns>The offset in design units.</returns>
    public static float TextBaselineOffsetFor(ParticleType type, Particle particle) =>
        TextSizeFor(type, particle) / 3f;
}

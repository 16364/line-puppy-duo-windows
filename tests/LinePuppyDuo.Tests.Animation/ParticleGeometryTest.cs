using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the data half of the particle renderer: the fixed heart/star outlines,
/// the fixed colours, the alpha ramps (smoke fades at 150 instead of 255), the
/// text sizes and the star spin speed.
/// </summary>
public class ParticleGeometryTest
{
    [Fact]
    public void heart_outline_matches_the_kotlin_path()
    {
        var heart = ParticleGeometry.Heart;

        Assert.Equal(6, heart.Count);
        Assert.Equal(PathSegmentKind.MoveTo, heart[0].Kind);
        Assert.Equal(0f, heart[0].X1);
        Assert.Equal(3.8f, heart[0].Y1);
        Assert.Equal(PathSegmentKind.CubicTo, heart[1].Kind);
        Assert.Equal(-5.6f, heart[1].X1);
        Assert.Equal(-1.8f, heart[1].Y1);
        Assert.Equal(PathSegmentKind.CubicTo, heart[4].Kind);
        Assert.Equal(6.4f, heart[4].X1);
        Assert.Equal(-5.4f, heart[4].Y1);
        Assert.Equal(5.6f, heart[4].X2);
        Assert.Equal(-1.8f, heart[4].Y2);
        Assert.Equal(0f, heart[4].X3);
        Assert.Equal(3.8f, heart[4].Y3);
        Assert.Equal(PathSegmentKind.Close, heart[5].Kind);
    }

    [Fact]
    public void star_outline_matches_the_kotlin_path()
    {
        var star = ParticleGeometry.Star;

        Assert.Equal(6, star.Count);
        Assert.Equal(PathSegmentKind.MoveTo, star[0].Kind);
        Assert.Equal(0f, star[0].X1);
        Assert.Equal(-5f, star[0].Y1);
        Assert.Equal(PathSegmentKind.QuadTo, star[1].Kind);
        Assert.Equal(0.9f, star[1].X1);
        Assert.Equal(-0.9f, star[1].Y1);
        Assert.Equal(5f, star[1].X3);
        Assert.Equal(0f, star[1].Y3);
        Assert.Equal(PathSegmentKind.QuadTo, star[4].Kind);
        Assert.Equal(-0.9f, star[4].X1);
        Assert.Equal(-0.9f, star[4].Y1);
        Assert.Equal(0f, star[4].X3);
        Assert.Equal(-5f, star[4].Y3);
        Assert.Equal(PathSegmentKind.Close, star[5].Kind);
    }

    [Fact]
    public void path_segment_factories_fill_the_expected_kind_and_points()
    {
        var move = PathSegment.MoveTo(1f, 2f);
        var cubic = PathSegment.CubicTo(1f, 2f, 3f, 4f, 5f, 6f);
        var quad = PathSegment.QuadTo(1f, 2f, 3f, 4f);
        var close = PathSegment.Close();

        Assert.Equal(PathSegmentKind.MoveTo, move.Kind);
        Assert.Equal(1f, move.X1);
        Assert.Equal(2f, move.Y1);
        Assert.Equal(1f, move.X3);
        Assert.Equal(2f, move.Y3);

        Assert.Equal(PathSegmentKind.CubicTo, cubic.Kind);
        Assert.Equal(5f, cubic.X3);
        Assert.Equal(6f, cubic.Y3);

        Assert.Equal(PathSegmentKind.QuadTo, quad.Kind);
        Assert.Equal(0f, quad.X2);
        Assert.Equal(3f, quad.X3);
        Assert.Equal(4f, quad.Y3);

        Assert.Equal(PathSegmentKind.Close, close.Kind);
    }

    [Fact]
    public void alpha_uses_255_for_every_type_but_smoke()
    {
        Assert.Equal(255, ParticleGeometry.AlphaFor(ParticleType.Heart, 1f));
        Assert.Equal(127, ParticleGeometry.AlphaFor(ParticleType.Heart, 0.5f));
        Assert.Equal(0, ParticleGeometry.AlphaFor(ParticleType.Note, 0f));
        Assert.Equal(255, ParticleGeometry.AlphaFor(ParticleType.Star, 1f));
    }

    [Fact]
    public void smoke_alpha_uses_the_150_scale()
    {
        Assert.Equal(150, ParticleGeometry.AlphaFor(ParticleType.Smoke, 1f));
        Assert.Equal(75, ParticleGeometry.AlphaFor(ParticleType.Smoke, 0.5f));
        Assert.Equal(0, ParticleGeometry.AlphaFor(ParticleType.Smoke, 0f));
    }

    [Fact]
    public void alpha_ratio_is_clamped()
    {
        Assert.Equal(255, ParticleGeometry.AlphaFor(ParticleType.Heart, 2f));
        Assert.Equal(0, ParticleGeometry.AlphaFor(ParticleType.Heart, -1f));
        Assert.Equal(150, ParticleGeometry.AlphaFor(ParticleType.Smoke, 2f));
        Assert.Equal(0, ParticleGeometry.AlphaFor(ParticleType.Smoke, -1f));
    }

    [Fact]
    public void particle_colours_match_the_kotlin_palette()
    {
        // In the Kotlin palette HEART and ROSE are the same value, so both
        // breeds emit identically coloured hearts. Locked deliberately.
        Assert.Equal(0xFFF4A9AEu, ParticleGeometry.ColorFor(ParticleType.Heart, PuppyCharacter.Maltese));
        Assert.Equal(0xFFF4A9AEu, ParticleGeometry.ColorFor(ParticleType.Heart, PuppyCharacter.GoldenRetriever));
        Assert.Equal(0xFFF2D65Cu, ParticleGeometry.ColorFor(ParticleType.Star, PuppyCharacter.Maltese));
        Assert.Equal(0xFFF4A9AEu, ParticleGeometry.ColorFor(ParticleType.Star, PuppyCharacter.GoldenRetriever));
        Assert.Equal(0xFFE58FA2u, ParticleGeometry.ColorFor(ParticleType.Note, PuppyCharacter.Maltese));
        Assert.Equal(0xFF6F6A66u, ParticleGeometry.ColorFor(ParticleType.Zzz, PuppyCharacter.Maltese));
        Assert.Equal(0xFFFFFFFFu, ParticleGeometry.ColorFor(ParticleType.Smoke, PuppyCharacter.Maltese));
    }

    [Fact]
    public void note_text_size_is_seven_plus_twice_the_particle_size()
    {
        var particle = new Particle(ParticleType.Note, 0f, 0f, 0f, 0f, 500f, 1000f, 2f, 0f);

        Assert.Equal(11f, ParticleGeometry.TextSizeFor(ParticleType.Note, particle));
        FloatAssert.Near(11f / 3f, ParticleGeometry.TextBaselineOffsetFor(ParticleType.Note, particle));
    }

    [Fact]
    public void zzz_text_size_grows_as_the_particle_ages()
    {
        var young = new Particle(ParticleType.Zzz, 0f, 0f, 0f, 0f, 1000f, 1000f, 1f, 0f);
        var old = new Particle(ParticleType.Zzz, 0f, 0f, 0f, 0f, 500f, 1000f, 1f, 0f);

        Assert.Equal(7f, ParticleGeometry.TextSizeFor(ParticleType.Zzz, young));
        Assert.Equal(9.5f, ParticleGeometry.TextSizeFor(ParticleType.Zzz, old));
        FloatAssert.Near(9.5f / 3f, ParticleGeometry.TextBaselineOffsetFor(ParticleType.Zzz, old));
    }

    [Fact]
    public void non_text_particles_have_no_text_size()
    {
        var particle = new Particle(ParticleType.Heart, 0f, 0f, 0f, 0f, 500f, 1000f, 2f, 0f);

        Assert.Equal(0f, ParticleGeometry.TextSizeFor(ParticleType.Heart, particle));
        Assert.Equal(0f, ParticleGeometry.TextBaselineOffsetFor(ParticleType.Heart, particle));
    }

    [Fact]
    public void glyphs_and_spin_match_the_kotlin_constants()
    {
        Assert.Equal("♪", ParticleGeometry.NoteText);
        Assert.Equal("Z", ParticleGeometry.ZzzText);
        Assert.Equal(150f, ParticleGeometry.SmokeAlphaScale);
        Assert.Equal(255f, ParticleGeometry.DefaultAlphaScale);
        Assert.Equal(120f, ParticleGeometry.StarSpinDegreesPerSecond);
    }

    [Fact]
    public void particle_type_values_match_the_kotlin_constants()
    {
        Assert.Equal(0, (int)ParticleType.Heart);
        Assert.Equal(1, (int)ParticleType.Note);
        Assert.Equal(2, (int)ParticleType.Zzz);
        Assert.Equal(3, (int)ParticleType.Smoke);
        Assert.Equal(4, (int)ParticleType.Star);
    }
}

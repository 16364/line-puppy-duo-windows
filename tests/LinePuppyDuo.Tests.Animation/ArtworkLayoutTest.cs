using LinePuppyDuo.Core.Animation;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the artwork layout maths ported from <c>PuppyBitmapRenderer.place()</c>:
/// the reference artwork is scaled proportionally to 114 design units tall, its
/// bottom edge sits on the ground line <c>y = 126</c> and it is horizontally
/// centred inside the 140-unit design space.
/// </summary>
/// <remarks>
/// Every float assertion uses <see cref="FloatAssert.Tolerance"/> = 1e-4.
/// </remarks>
public class ArtworkLayoutTest
{
    [Fact]
    public void design_space_constants_match_the_kotlin_original()
    {
        Assert.Equal(140f, ArtworkLayout.DesignSize);
        Assert.Equal(126f, ArtworkLayout.GroundY);
        Assert.Equal(114f, ArtworkLayout.TargetHeight);
        Assert.Equal(ArtworkLayout.TargetHeight, PetAnimator.ArtworkHeightUnits);
        Assert.Equal(ArtworkLayout.DesignSize, PetAnimator.DesignSize);
        Assert.Equal(ArtworkLayout.GroundY, PetAnimator.GroundY);
    }

    [Fact]
    public void a_two_to_one_portrait_is_scaled_to_height_114_and_centred()
    {
        // scale = 114 / 800 = 0.1425; width = 400 * 0.1425 = 57; left = (140-57)/2 = 41.5
        var rect = ArtworkLayout.Place(400, 800);

        FloatAssert.Near(41.5f, rect.Left);
        FloatAssert.Near(12f, rect.Top);
        FloatAssert.Near(98.5f, rect.Right);
        FloatAssert.Near(126f, rect.Bottom);
        FloatAssert.Near(57f, rect.Width);
        FloatAssert.Near(114f, rect.Height);
    }

    [Fact]
    public void a_square_source_becomes_114_units_wide_and_centred()
    {
        // scale = 114 / 100 = 1.14; width = 100 * 1.14 = 114; left = (140-114)/2 = 13
        var rect = ArtworkLayout.Place(100, 100);

        FloatAssert.Near(13f, rect.Left);
        FloatAssert.Near(127f, rect.Right);
        FloatAssert.Near(114f, rect.Width);
        FloatAssert.Near(114f, rect.Height);
        FloatAssert.Near(12f, rect.Top);
        FloatAssert.Near(126f, rect.Bottom);
    }

    [Fact]
    public void a_wider_than_tall_source_overflows_symmetrically()
    {
        // scale = 114 / 114 = 1; width = 200; left = (140-200)/2 = -30
        var rect = ArtworkLayout.Place(200, 114);

        FloatAssert.Near(-30f, rect.Left);
        FloatAssert.Near(170f, rect.Right);
        FloatAssert.Near(200f, rect.Width);
        FloatAssert.Near(114f, rect.Height);
    }

    [Theory]
    [InlineData(37, 53)]
    [InlineData(1, 1)]
    [InlineData(1080, 1920)]
    [InlineData(114, 114)]
    public void every_source_keeps_the_target_height_ground_line_and_centre(int width, int height)
    {
        var rect = ArtworkLayout.Place(width, height);

        FloatAssert.Near(114f, rect.Height);
        FloatAssert.Near(12f, rect.Top);
        FloatAssert.Near(126f, rect.Bottom);
        FloatAssert.Near(140f, rect.Left + rect.Right);
        // Proportional: destination aspect ratio equals the source aspect ratio.
        FloatAssert.Near((float)width / height, rect.Width / rect.Height);
    }

    [Fact]
    public void the_scene_props_keep_their_kotlin_rectangles()
    {
        Assert.Equal(new DesignRect(54f, 113f, 86f, 124f), ArtworkLayout.BowlRect);
        Assert.Equal(new DesignRect(59f, 111f, 81f, 117f), ArtworkLayout.FoodRect);
        Assert.Equal(new DesignRect(40f, 123.5f, 100f, 130f), ArtworkLayout.ShadowRect);
    }

    [Fact]
    public void the_scene_colours_and_stroke_keep_their_kotlin_values()
    {
        Assert.Equal(0xFFF3EFE4u, ArtworkLayout.BowlFillColor);
        Assert.Equal(0xFF2B2B2Bu, ArtworkLayout.BowlInkColor);
        Assert.Equal(0xFFD9A441u, ArtworkLayout.FoodFillColor);
        Assert.Equal(2.4f, ArtworkLayout.BowlStrokeWidth);
        Assert.Equal(26, ArtworkLayout.ShadowAlphaDragged);
        Assert.Equal(34, ArtworkLayout.ShadowAlphaNormal);
    }

    [Fact]
    public void a_3d_sprite_frame_is_scaled_to_the_character_height()
    {
        // 114 / 144 = 0.7917 design units per pixel
        var rect = ArtworkLayout.PlaceSprite(
            ArtworkLayout.SpriteFrameSize,
            ArtworkLayout.SpriteCharacterHeightPx,
            ArtworkLayout.SpriteGroundPx);

        FloatAssert.Near(152f, rect.Width);
        FloatAssert.Near(152f, rect.Height);
        FloatAssert.Near(-6f, rect.Left);
        FloatAssert.Near(146f, rect.Right);
        FloatAssert.Near(140f, rect.Left + rect.Right);
        // the feet are 8 px above the frame's bottom, i.e. 6.33 units below
        // the ground line
        FloatAssert.Near(132.3333f, rect.Bottom);
        FloatAssert.Near(-19.6667f, rect.Top);
    }

    [Fact]
    public void the_3d_sprite_frame_keeps_the_ground_line()
    {
        var rect = ArtworkLayout.PlaceSprite(
            ArtworkLayout.SpriteFrameSize,
            ArtworkLayout.SpriteCharacterHeightPx,
            ArtworkLayout.SpriteGroundPx);

        // the character's feet: the frame's bottom minus the 8 px margin
        var feet = rect.Bottom - (ArtworkLayout.SpriteGroundPx * (ArtworkLayout.TargetHeight / ArtworkLayout.SpriteCharacterHeightPx));
        FloatAssert.Near(ArtworkLayout.GroundY, feet);
    }

    [Fact]
    public void design_rect_reports_width_and_height()
    {
        var rect = new DesignRect(10f, 20f, 40f, 60f);

        Assert.Equal(30f, rect.Width);
        Assert.Equal(40f, rect.Height);
    }
}

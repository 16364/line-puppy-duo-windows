using LinePuppyDuo.Core.Animation;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the affine matrix maths of <see cref="Transform2D"/> against the
/// Android/Skia <c>Canvas</c> call order that the Kotlin original relies on.
/// </summary>
/// <remarks>
/// <para>
/// The composition order is the subtle part: the Kotlin
/// <c>LinePuppyView.onDraw</c> issues a sequence of
/// <c>canvas.scale()</c> / <c>canvas.rotate()</c> / <c>canvas.translate()</c>
/// calls and the <b>latest</b> call is the <b>outermost</b> transform. This
/// class pins that convention down with hand-computed component values, so a
/// future refactor of <see cref="Transform2D.Concat"/> cannot silently flip
/// the order of the whole-body animation.
/// </para>
/// <para>All float assertions use <see cref="FloatAssert.Tolerance"/> = 1e-4.</para>
/// </remarks>
public class Transform2DTest
{
    [Fact]
    public void identity_has_neutral_components()
    {
        var identity = Transform2D.Identity;

        FloatAssert.NearMatrix(1f, 0f, 0f, 1f, 0f, 0f, identity);
        Assert.True(identity.IsIdentity);
    }

    [Fact]
    public void identity_leaves_every_point_unchanged()
    {
        FloatAssert.NearPoint(3.5f, -2.25f, Transform2D.Identity.Apply(3.5f, -2.25f));
        Assert.Equal(Point2.Zero, Transform2D.Identity.Apply(Point2.Zero));
    }

    [Fact]
    public void translate_on_identity_shifts_by_the_delta()
    {
        var translate = Transform2D.Identity.Translate(5f, 7f);

        FloatAssert.NearMatrix(1f, 0f, 0f, 1f, 5f, 7f, translate);
        FloatAssert.NearPoint(6f, 8f, translate.Apply(1f, 1f));
        Assert.False(translate.IsIdentity);
    }

    [Fact]
    public void translate_after_scale_is_applied_after_the_scale()
    {
        // canvas.scale(2, 3); canvas.translate(10, 20) -> translate is outermost:
        // p -> p * (2, 3) -> + (10, 20)
        var matrix = Transform2D.Identity
            .Scale(2f, 3f, 0f, 0f)
            .Translate(10f, 20f);

        FloatAssert.NearMatrix(2f, 0f, 0f, 3f, 10f, 20f, matrix);
        FloatAssert.NearPoint(12f, 23f, matrix.Apply(1f, 1f));
    }

    [Fact]
    public void scale_with_pivot_keeps_the_pivot_fixed()
    {
        var scale = Transform2D.Identity.Scale(2f, 2f, 10f, 10f);

        FloatAssert.NearMatrix(2f, 0f, 0f, 2f, -10f, -10f, scale);
        FloatAssert.NearPoint(10f, 10f, scale.Apply(10f, 10f));
        FloatAssert.NearPoint(-10f, -10f, scale.Apply(0f, 0f));
        FloatAssert.NearPoint(30f, 30f, scale.Apply(20f, 20f));
    }

    [Fact]
    public void non_uniform_scale_with_pivot_scales_each_axis_independently()
    {
        var scale = Transform2D.Identity.Scale(2f, 0.5f, 10f, 10f);

        FloatAssert.NearMatrix(2f, 0f, 0f, 0.5f, -10f, 5f, scale);
        FloatAssert.NearPoint(10f, 10f, scale.Apply(10f, 10f));
        FloatAssert.NearPoint(30f, 11f, scale.Apply(20f, 12f));
    }

    [Fact]
    public void rotate_zero_degrees_is_identity_even_with_a_pivot()
    {
        var rotate = Transform2D.Identity.Rotate(0f, 70f, 126f);

        Assert.True(rotate.IsIdentity);
        FloatAssert.NearMatrix(1f, 0f, 0f, 1f, 0f, 0f, rotate);
    }

    [Fact]
    public void rotate_90_around_origin_maps_the_axes()
    {
        var rotate = Transform2D.Identity.Rotate(90f, 0f, 0f);

        // cos(pi/2) == 0, sin(pi/2) == 1 in single precision (within 1e-4).
        FloatAssert.NearMatrix(0f, 1f, -1f, 0f, 0f, 0f, rotate);
        FloatAssert.NearPoint(0f, 1f, rotate.Apply(1f, 0f));
        FloatAssert.NearPoint(-1f, 0f, rotate.Apply(0f, 1f));
    }

    [Fact]
    public void rotate_90_around_a_pivot_keeps_the_pivot_fixed()
    {
        var rotate = Transform2D.Identity.Rotate(90f, 70f, 70f);

        FloatAssert.NearPoint(70f, 70f, rotate.Apply(70f, 70f));
        FloatAssert.NearPoint(70f, 80f, rotate.Apply(80f, 70f));
        FloatAssert.NearPoint(60f, 70f, rotate.Apply(70f, 80f));
    }

    [Fact]
    public void rotate_180_around_origin_flips_both_axes()
    {
        var rotate = Transform2D.Identity.Rotate(180f, 0f, 0f);

        FloatAssert.NearMatrix(-1f, 0f, 0f, -1f, 0f, 0f, rotate);
        FloatAssert.NearPoint(-2f, -3f, rotate.Apply(2f, 3f));
    }

    [Fact]
    public void rotate_180_around_a_pivot_reverses_offsets_from_the_pivot()
    {
        var rotate = Transform2D.Identity.Rotate(180f, 70f, 70f);

        FloatAssert.NearPoint(70f, 70f, rotate.Apply(70f, 70f));
        FloatAssert.NearPoint(60f, 70f, rotate.Apply(80f, 70f));
        FloatAssert.NearPoint(70f, 60f, rotate.Apply(70f, 80f));
    }

    [Fact]
    public void concat_apply_equals_sequential_application()
    {
        // a.Concat(b).Apply(p) == b.Apply(a.Apply(p)) for every point.
        var a = Transform2D.Identity.Translate(3f, 4f);
        var b = Transform2D.Identity.Rotate(90f, 0f, 0f);
        var combined = a.Concat(b);

        foreach (var (x, y) in new[] { (0f, 0f), (1f, 0f), (0f, 1f), (5f, -2f) })
        {
            var sequential = b.Apply(a.Apply(x, y));
            FloatAssert.NearPoint(sequential.X, sequential.Y, combined.Apply(x, y), $"point ({x}, {y})");
        }

        // Hand-computed: (1, 0) -> translate -> (4, 4) -> rotate 90 -> (-4, 4).
        FloatAssert.NearPoint(-4f, 4f, combined.Apply(1f, 0f));
    }

    [Fact]
    public void concat_translation_then_scale_bakes_both_operations()
    {
        var combined = Transform2D.Identity
            .Translate(3f, 4f)
            .Scale(2f, 2f, 0f, 0f);

        // Translate is applied first, then the scale: (1,1) -> (4,5) -> (8,10).
        FloatAssert.NearMatrix(2f, 0f, 0f, 2f, 6f, 8f, combined);
        FloatAssert.NearPoint(8f, 10f, combined.Apply(1f, 1f));
    }

    [Fact]
    public void concat_scale_then_translation_bakes_both_operations()
    {
        var combined = Transform2D.Identity
            .Scale(2f, 2f, 0f, 0f)
            .Translate(3f, 4f);

        // Scale is applied first, then the translation: (1,1) -> (2,2) -> (5,6).
        FloatAssert.NearMatrix(2f, 0f, 0f, 2f, 3f, 4f, combined);
        FloatAssert.NearPoint(5f, 6f, combined.Apply(1f, 1f));
    }

    [Fact]
    public void concat_with_identity_on_either_side_preserves_the_matrix()
    {
        var matrix = new Transform2D(1.5f, 0.25f, -0.75f, 2f, 12f, -34f);

        FloatAssert.NearMatrix(matrix, matrix.Concat(Transform2D.Identity));
        FloatAssert.NearMatrix(matrix, Transform2D.Identity.Concat(matrix));
    }

    [Fact]
    public void apply_point_overload_matches_the_component_apply()
    {
        var matrix = new Transform2D(1.5f, 0.25f, -0.75f, 2f, 12f, -34f);

        var fromComponents = matrix.Apply(7f, -3f);
        var fromPoint = matrix.Apply(new Point2(7f, -3f));

        Assert.Equal(fromComponents.X, fromPoint.X);
        Assert.Equal(fromComponents.Y, fromPoint.Y);
    }

    [Fact]
    public void equals_compares_all_six_components()
    {
        var matrix = new Transform2D(1f, 2f, 3f, 4f, 5f, 6f);

        Assert.Equal(matrix, new Transform2D(1f, 2f, 3f, 4f, 5f, 6f));
        Assert.NotEqual(matrix, new Transform2D(1f, 2f, 3f, 4f, 5f, 7f));
        Assert.True(matrix.Equals(new Transform2D(1f, 2f, 3f, 4f, 5f, 6f)));
    }
}

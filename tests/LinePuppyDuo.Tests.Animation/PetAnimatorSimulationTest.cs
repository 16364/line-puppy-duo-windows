using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the remaining per-frame simulation contract of <see cref="PetAnimator"/>:
/// the blink schedule (first blink after 3 s, 130 ms long), the drag damping
/// (<c>0.82</c> per frame unless the pet is dragged), the drag pixel-to-design
/// conversion, the "did anything visibly change" snapshot used through
/// <see cref="PetAnimator.CommitFrame"/>, and the composition contract of
/// <see cref="PetFrame"/> (<c>Body</c> == breathing * state * poof * facing).
/// </summary>
public class PetAnimatorSimulationTest
{
    private static PetAnimator NewAnimator(PuppyCharacter character = PuppyCharacter.Maltese)
    {
        var animator = new PetAnimator(character, new Random(1234));
        animator.Tick(0L, 0);
        return animator;
    }

    [Fact]
    public void a_fresh_animator_starts_idle_facing_right_with_scale_one()
    {
        var animator = new PetAnimator(PuppyCharacter.GoldenRetriever);

        Assert.Equal(PuppyState.Idle, animator.State);
        Assert.Equal(PuppyCharacter.GoldenRetriever, animator.Character);
        Assert.Equal(1f, animator.BreathScale);
        Assert.Equal(0.0, animator.TimeSeconds);
        Assert.False(animator.FacingLeft);
        Assert.False(animator.PoofActive);
        Assert.False(animator.Blinking);
        Assert.False(animator.Collapsed);
        Assert.Empty(animator.Particles);
        Assert.Equal(1f, animator.PoofScale);
    }

    [Fact]
    public void the_first_blink_starts_three_seconds_after_the_first_frame_and_lasts_130_ms()
    {
        var animator = new PetAnimator();
        animator.Tick(0L, 0); // schedules the first blink at 3000 ms

        animator.Tick(2999L, 0);
        Assert.False(animator.Blinking);

        animator.Tick(3000L, 0);
        Assert.True(animator.Blinking);

        animator.Tick(3129L, 0); // 129 ms into the blink
        Assert.True(animator.Blinking);

        animator.Tick(3130L, 0); // exactly 130 ms
        Assert.False(animator.Blinking);
    }

    [Fact]
    public void drag_velocity_is_damped_by_082_per_frame_while_not_dragged()
    {
        var animator = NewAnimator();
        animator.SetDragVector(10f, 20f);

        animator.Tick(1L, 16);

        FloatAssert.Near(8.2f, animator.DragVelocityX);
        FloatAssert.Near(16.4f, animator.DragVelocityY);

        animator.Tick(2L, 16);
        FloatAssert.Near(6.724f, animator.DragVelocityX);
        FloatAssert.Near(13.448f, animator.DragVelocityY);
    }

    [Fact]
    public void drag_velocity_is_not_damped_while_the_pet_is_dragged()
    {
        var animator = NewAnimator();
        animator.SetDragged(true);
        animator.SetDragVector(10f, 20f);

        animator.Tick(1L, 16);

        Assert.Equal(10f, animator.DragVelocityX);
        Assert.Equal(20f, animator.DragVelocityY);
    }

    [Fact]
    public void clear_drag_zeroes_both_velocity_components()
    {
        var animator = NewAnimator();
        animator.SetDragVector(10f, 20f);

        animator.ClearDrag();

        Assert.Equal(0f, animator.DragVelocityX);
        Assert.Equal(0f, animator.DragVelocityY);
    }

    [Fact]
    public void set_drag_vector_pixels_converts_with_the_inverse_pixels_per_unit()
    {
        var animator = NewAnimator();

        animator.SetDragVectorPixels(100f, 200f, 2f);

        Assert.Equal(50f, animator.DragVelocityX);
        Assert.Equal(100f, animator.DragVelocityY);

        // A non-positive unit falls back to a scale of 1, exactly like Kotlin.
        animator.SetDragVectorPixels(100f, 200f, 0f);
        Assert.Equal(100f, animator.DragVelocityX);
        Assert.Equal(200f, animator.DragVelocityY);
    }

    [Fact]
    public void pixels_per_design_unit_is_round_tripped()
    {
        var animator = NewAnimator();

        animator.PixelsPerDesignUnit = 2.5f;

        Assert.Equal(2.5f, animator.PixelsPerDesignUnit);
    }

    [Fact]
    public void an_untouched_idle_frame_reports_no_visible_change()
    {
        var animator = new PetAnimator();

        Assert.False(animator.Tick(0L, 0));
        animator.CommitFrame();
        Assert.False(animator.Tick(0L, 0));
    }

    [Fact]
    public void a_state_change_is_always_reported_as_a_visible_change()
    {
        var animator = NewAnimator();
        animator.CommitFrame();

        animator.PlayState(PuppyState.Happy);

        Assert.True(animator.Tick(1L, 0));
    }

    [Fact]
    public void a_character_change_is_always_reported_as_a_visible_change()
    {
        var animator = NewAnimator();
        animator.CommitFrame();

        animator.SetCharacter(PuppyCharacter.GoldenRetriever);

        Assert.True(animator.Tick(1L, 0));
    }

    [Fact]
    public void a_facing_flip_is_reported_as_a_visible_change()
    {
        var animator = NewAnimator();
        animator.CommitFrame();

        animator.SetFacingLeft(true);

        Assert.True(animator.Tick(1L, 0));
    }

    [Fact]
    public void the_dragged_state_is_always_dirty()
    {
        var animator = NewAnimator();
        animator.SetDragged(true);
        animator.CommitFrame();

        // Dragged always redraws (the inertia transform depends on the drag
        // velocity, which the dirty check does not compare).
        Assert.True(animator.Tick(1L, 0));
    }

    [Fact]
    public void a_collapse_change_is_reported_as_a_visible_change()
    {
        var animator = NewAnimator();
        animator.CommitFrame();

        animator.SetCollapsed(true);

        Assert.True(animator.Tick(1L, 0));
        Assert.True(animator.Collapsed);
    }

    [Fact]
    public void the_frame_body_is_the_composition_of_the_breath_state_poof_and_facing_layers()
    {
        var animator = new PetAnimator(PuppyCharacter.GoldenRetriever, new Random(1234));
        animator.Tick(0L, 0);
        animator.PlayState(PuppyState.Walk);
        animator.SetFacingLeft(true);
        animator.Tick(96L, 16); // advance the breathing clock a little

        var frame = animator.BuildFrame();
        var recomposed = frame.StateTransform
            .Concat(frame.PoofTransform)
            .Concat(frame.FacingTransform);

        FloatAssert.NearMatrix(recomposed, frame.Body);
        Assert.Same(animator.Particles, frame.Particles);
        Assert.Equal(animator.TimeSeconds, frame.TimeSeconds);
        Assert.Equal(animator.EarSpring, frame.EarSpring);
        Assert.Equal(animator.TailAngle, frame.TailAngle);
        Assert.Equal(animator.Blinking, frame.Blinking);
        Assert.Equal(animator.FacingLeft, frame.FacingLeft);
        Assert.Equal(animator.State, frame.State);
        Assert.Equal(animator.Character, frame.Character);
    }

    [Fact]
    public void the_frame_body_composition_also_holds_during_a_swapped_poof()
    {
        var animator = NewAnimator(PuppyCharacter.Maltese);
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);
        animator.Tick(270L, 16); // swapped, mid-poof, overshooting

        var frame = animator.BuildFrame();
        var recomposed = frame.StateTransform
            .Concat(frame.PoofTransform)
            .Concat(frame.FacingTransform);

        Assert.True(frame.PoofActive);
        Assert.False(frame.PoofTransform.IsIdentity);
        FloatAssert.NearMatrix(recomposed, frame.Body);
    }

    [Fact]
    public void the_frame_exposes_the_breath_scale_and_the_simulated_ear_and_tail()
    {
        var animator = new PetAnimator();
        animator.Tick(0L, 0);
        animator.PlayState(PuppyState.Happy);
        animator.Tick(500, 20);

        var frame = animator.BuildFrame();

        FloatAssert.Near(animator.BreathScale, frame.BreathScale);
        Assert.False(frame.FacingLeft);
        Assert.False(frame.PoofActive);
        Assert.Equal(1f, frame.PoofScale);
        Assert.True(frame.PoofTransform.IsIdentity);
        Assert.True(frame.FacingTransform.IsIdentity);
    }
}

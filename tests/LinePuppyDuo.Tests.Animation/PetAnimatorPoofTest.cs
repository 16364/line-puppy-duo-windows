using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the character-switch "poof" timeline: 9 smoke particles on start, the
/// character swap at exactly 180 ms, the overshooting <c>0.80 -> 1.00</c> scale,
/// the end at exactly 360 ms followed by the 2800 ms signature move, the
/// facing flip and the "eat" frame flag.
/// </summary>
/// <remarks>
/// All timestamps are fed through <see cref="PetAnimator.Tick(long, int)"/> with
/// a zero delta, so the test advances the relative millisecond timeline by
/// exact amounts without perturbing the breathing clock.
/// </remarks>
public class PetAnimatorPoofTest
{
    private static PetAnimator NewAnimator(PuppyCharacter character = PuppyCharacter.Maltese)
    {
        var animator = new PetAnimator(character, new Random(1234));
        animator.Tick(0L, 0);
        return animator;
    }

    [Fact]
    public void switching_spawns_nine_smoke_particles_and_enters_idle()
    {
        var animator = NewAnimator();

        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        Assert.True(animator.PoofActive);
        Assert.Equal(PuppyState.Idle, animator.State);
        Assert.Equal(PuppyCharacter.Maltese, animator.Character);
        Assert.Equal(1f, animator.PoofScale);
        Assert.Equal(9, animator.Particles.Count);
        Assert.All(animator.Particles, particle => Assert.Equal(ParticleType.Smoke, particle.Type));
    }

    [Fact]
    public void switching_clears_the_previous_particles()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);
        animator.Tick(140L, 0); // first heart spawns
        Assert.Single(animator.Particles);

        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        Assert.Equal(9, animator.Particles.Count);
        Assert.All(animator.Particles, particle => Assert.Equal(ParticleType.Smoke, particle.Type));
    }

    [Fact]
    public void the_character_does_not_swap_before_180_ms()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        animator.Tick(179L, 0);

        Assert.Equal(PuppyCharacter.Maltese, animator.Character);
        Assert.True(animator.PoofActive);
        Assert.Equal(1f, animator.PoofScale);
        Assert.True(animator.BuildFrame().PoofTransform.IsIdentity);
    }

    [Fact]
    public void the_character_swaps_at_exactly_180_ms_and_the_poof_scale_starts_at_080()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        animator.Tick(180L, 0);

        Assert.Equal(PuppyCharacter.GoldenRetriever, animator.Character);
        Assert.True(animator.PoofActive);
        FloatAssert.Near(0.80f, animator.PoofScale);

        var frame = animator.BuildFrame();
        Assert.True(frame.PoofActive);
        FloatAssert.Near(0.80f, frame.PoofScale);
        // Poof scale around (70, 108): Tx = 70 - 0.8*70 = 14, Ty = 108 - 0.8*108 = 21.6.
        FloatAssert.NearMatrix(0.8f, 0f, 0f, 0.8f, 14f, 21.6f, frame.PoofTransform);
        // The breathing clock did not advance (dt == 0), so the body is exactly
        // the breath(=identity) * state(Idle, Golden visualScale 1.06) * poof
        // chain: A = 1.06 * 0.8 = 0.848, Tx = 14 + 0.8*(-4.2) = 10.64,
        // Ty = 21.6 + 0.8*(-7.56) = 15.552.
        FloatAssert.NearMatrix(0.848f, 0f, 0f, 0.848f, 10.64f, 15.552f, frame.Body);
    }

    [Fact]
    public void the_poof_scale_overshoots_above_one_at_the_halfway_point()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        animator.Tick(180L, 0);
        animator.Tick(270L, 0); // progress = (270-180)/180 = 0.5 -> overshoot 1.125

        // 0.80 + 0.20 * 1.125 = 1.025
        FloatAssert.Near(1.025f, animator.PoofScale);
    }

    [Fact]
    public void the_poof_ends_at_exactly_360_ms_and_starts_the_signature()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        animator.Tick(359L, 0);
        Assert.True(animator.PoofActive);
        Assert.Equal(PuppyState.Idle, animator.State);

        animator.Tick(360L, 0);
        Assert.False(animator.PoofActive);
        Assert.Equal(PuppyState.Signature, animator.State);
        Assert.Equal(PuppyCharacter.GoldenRetriever, animator.Character);
        Assert.Equal(1f, animator.PoofScale);

        // The signature move plays for its full 2800 ms default duration.
        animator.Tick(3159L, 0);
        Assert.Equal(PuppyState.Signature, animator.State);

        animator.Tick(3160L, 0);
        Assert.Equal(PuppyState.Idle, animator.State);
    }

    [Fact]
    public void the_switch_raises_idle_and_then_signature_state_changed_events()
    {
        var animator = NewAnimator();
        var seen = new List<PuppyState>();
        animator.StateChanged += state => seen.Add(state);

        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);
        Assert.Equal(new[] { PuppyState.Idle }, seen);

        animator.Tick(360L, 0);
        Assert.Equal(new[] { PuppyState.Idle, PuppyState.Signature }, seen);
    }

    [Fact]
    public void play_state_and_tap_reaction_are_ignored_while_the_poof_is_running()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        // Kotlin's playState() bails out with `if (poofActive) return`, so all
        // three entry points below must be swallowed.
        animator.PlayState(PuppyState.Happy);
        animator.PlayTapReaction();
        animator.SetDragged(true);

        Assert.Equal(PuppyState.Idle, animator.State);

        animator.Tick(180L, 0);
        Assert.Equal(PuppyCharacter.GoldenRetriever, animator.Character);
        Assert.Equal(PuppyState.Idle, animator.State);

        // Only the end of the poof itself starts the signature.
        animator.Tick(360L, 0);
        Assert.Equal(PuppyState.Signature, animator.State);
    }

    [Fact]
    public void switching_to_the_same_character_is_ignored()
    {
        var animator = NewAnimator();

        animator.SwitchCharacter(PuppyCharacter.Maltese);

        Assert.False(animator.PoofActive);
        Assert.Empty(animator.Particles);
        Assert.Equal(PuppyCharacter.Maltese, animator.Character);
    }

    [Fact]
    public void a_second_switch_while_the_poof_is_running_is_ignored()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        animator.Tick(180L, 0); // swapped to Golden, but the poof is still running
        animator.SwitchCharacter(PuppyCharacter.Maltese); // must be ignored

        Assert.True(animator.PoofActive);
        Assert.Equal(PuppyCharacter.GoldenRetriever, animator.Character);

        animator.Tick(360L, 0);
        Assert.Equal(PuppyState.Signature, animator.State);
        Assert.Equal(PuppyCharacter.GoldenRetriever, animator.Character);
    }

    [Fact]
    public void switching_back_after_a_completed_poof_starts_a_new_poof()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);
        animator.Tick(360L, 0);
        Assert.Equal(PuppyCharacter.GoldenRetriever, animator.Character);

        animator.SwitchCharacter(PuppyCharacter.Maltese);
        Assert.True(animator.PoofActive);

        animator.Tick(360L + 180L, 0);
        Assert.Equal(PuppyCharacter.Maltese, animator.Character);
    }

    [Fact]
    public void set_character_cancels_a_running_poof()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);

        animator.SetCharacter(PuppyCharacter.Maltese);

        Assert.False(animator.PoofActive);
        Assert.Equal(PuppyCharacter.Maltese, animator.Character);
        Assert.Empty(animator.Particles);
        Assert.Equal(PuppyState.Idle, animator.State);
    }

    [Fact]
    public void facing_left_mirrors_the_artwork_around_x_equals_70()
    {
        var animator = NewAnimator();
        animator.SetFacingLeft(true);

        var frame = animator.BuildFrame();

        Assert.True(frame.FacingLeft);
        // scale(-1, 1, 70, 70): A = -1, D = 1, Tx = 70 - (-1)*70 = 140.
        FloatAssert.NearMatrix(-1f, 0f, 0f, 1f, 140f, 0f, frame.FacingTransform);
        FloatAssert.NearMatrix(-1f, 0f, 0f, 1f, 140f, 0f, frame.Body);
        // The pivot itself stays put; a point right of it lands left of it.
        FloatAssert.NearPoint(70f, 70f, frame.Body.Apply(70f, 70f));
        FloatAssert.NearPoint(60f, 70f, frame.Body.Apply(80f, 70f));

        animator.SetFacingLeft(false);
        Assert.True(animator.BuildFrame().FacingTransform.IsIdentity);
        Assert.False(animator.FacingLeft);
    }

    [Fact]
    public void only_the_eat_state_asks_for_the_food_bowl()
    {
        var animator = NewAnimator();

        animator.PlayState(PuppyState.Idle);
        Assert.False(animator.BuildFrame().ShowBowl);

        animator.PlayState(PuppyState.Eat);
        Assert.True(animator.BuildFrame().ShowBowl);

        animator.PlayState(PuppyState.Signature);
        Assert.False(animator.BuildFrame().ShowBowl);
    }

    [Fact]
    public void the_frame_alpha_is_always_one_like_the_kotlin_renderer()
    {
        var animator = NewAnimator();

        foreach (var state in Enum.GetValues<PuppyState>())
        {
            animator.PlayState(state);
            Assert.Equal(1f, animator.BuildFrame().Alpha);
        }
    }
}

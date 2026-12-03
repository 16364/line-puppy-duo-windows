using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the per-state particle emission cadence of <see cref="PetAnimator"/>
/// (Kotlin <c>spawnParticlesIfNeeded</c>): the interval of every emitting state,
/// the particle type it emits, the continued cadence, the "no particles in
/// idle" rule, the collapse suppression and the smoke lifetime of the switch.
/// </summary>
/// <remarks>
/// The cadence is driven by <see cref="PetAnimator.Tick(int)"/> in fixed
/// millisecond steps; the seeded <see cref="Random"/> only affects shape
/// values, never the schedule.
/// </remarks>
public class PetAnimatorParticleTest
{
    private static PetAnimator NewAnimator()
    {
        var animator = new PetAnimator(PuppyCharacter.Maltese, new Random(1234));
        animator.Tick(0L, 0);
        return animator;
    }

    private static void Advance(PetAnimator animator, int totalMs, int step = 10)
    {
        int remaining = totalMs;
        while (remaining > 0)
        {
            int delta = Math.Min(step, remaining);
            animator.Tick(delta);
            remaining -= delta;
        }
    }

    [Theory]
    [InlineData(PuppyState.Happy, 140, ParticleType.Heart)]
    [InlineData(PuppyState.Signature, 120, ParticleType.Heart)]
    [InlineData(PuppyState.Wave, 200, ParticleType.Heart)]
    [InlineData(PuppyState.Laugh, 130, ParticleType.Heart)]
    [InlineData(PuppyState.Eat, 420, ParticleType.Note)]
    [InlineData(PuppyState.Sleep, 520, ParticleType.Zzz)]
    [InlineData(PuppyState.Jump, 150, ParticleType.Star)]
    [InlineData(PuppyState.Spin, 120, ParticleType.Star)]
    public void each_state_emits_its_particle_type_at_its_interval(
        PuppyState state,
        int intervalMs,
        ParticleType expectedType)
    {
        var animator = NewAnimator();
        animator.PlayState(state);

        Assert.Empty(animator.Particles);

        Advance(animator, intervalMs - 10);
        Assert.Empty(animator.Particles);

        Advance(animator, 10);
        Assert.Single(animator.Particles);
        Assert.Equal(expectedType, animator.Particles[0].Type);
    }

    [Fact]
    public void the_happy_state_keeps_emitting_every_140_ms()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);

        Advance(animator, 140);
        Assert.Single(animator.Particles);

        Advance(animator, 130);
        Assert.Single(animator.Particles);

        Advance(animator, 10);
        Assert.Equal(2, animator.Particles.Count);

        Advance(animator, 140);
        Assert.Equal(3, animator.Particles.Count);
        Assert.All(animator.Particles, particle => Assert.Equal(ParticleType.Heart, particle.Type));
    }

    [Fact]
    public void the_eat_state_emits_a_note_every_420_ms()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Eat);

        Advance(animator, 420);
        Assert.Single(animator.Particles);

        Advance(animator, 420);
        Assert.Equal(2, animator.Particles.Count);
        Assert.All(animator.Particles, particle => Assert.Equal(ParticleType.Note, particle.Type));
    }

    [Fact]
    public void the_sleep_state_emits_a_zzz_every_520_ms()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Sleep);

        Advance(animator, 520);
        Assert.Single(animator.Particles);

        Advance(animator, 520);
        Assert.Equal(2, animator.Particles.Count);
        Assert.All(animator.Particles, particle => Assert.Equal(ParticleType.Zzz, particle.Type));
    }

    [Fact]
    public void idle_emits_no_particles()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Idle);

        Advance(animator, 3000);

        Assert.Empty(animator.Particles);
    }

    [Fact]
    public void a_collapsed_pet_does_not_emit_particles()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);
        Advance(animator, 140);
        Assert.Single(animator.Particles);

        animator.SetCollapsed(true);
        Assert.True(animator.Collapsed);
        Assert.Empty(animator.Particles);

        Advance(animator, 1000);
        Assert.Empty(animator.Particles);
    }

    [Fact]
    public void the_switch_smoke_particles_expire_after_their_360_ms_lifetime()
    {
        var animator = NewAnimator();
        animator.SwitchCharacter(PuppyCharacter.GoldenRetriever);
        Assert.Equal(9, animator.Particles.Count);

        Advance(animator, 350);
        Assert.Equal(9, animator.Particles.Count);

        // At 360 ms the smoke life reaches zero; the same tick also ends the
        // poof, so no new particle has been emitted yet.
        Advance(animator, 10);
        Assert.Empty(animator.Particles);
    }

    [Fact]
    public void every_emitted_particle_is_alive_with_a_valid_life()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);

        Advance(animator, 560); // hearts at 140, 280, 420 and 560; none has expired yet

        Assert.Equal(4, animator.Particles.Count);
        Assert.All(
            animator.Particles,
            particle =>
            {
                Assert.Equal(ParticleType.Heart, particle.Type);
                Assert.True(particle.MaxLife > 0f);
                Assert.True(particle.Life > 0f);
                Assert.True(particle.Life <= particle.MaxLife);
                Assert.True(particle.Size > 0f);
            });
    }

    [Fact]
    public void the_frame_particle_list_is_a_live_view_of_the_animator_pool()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);
        Advance(animator, 140);

        var frame = animator.BuildFrame();

        Assert.Same(animator.Particles, frame.Particles);
        Assert.Single(frame.Particles);
    }
}

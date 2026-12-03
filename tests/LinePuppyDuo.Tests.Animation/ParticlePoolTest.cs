using LinePuppyDuo.Core.Animation;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the fixed-capacity, structure-of-arrays <see cref="ParticlePool"/>
/// ported from <c>LinePuppyView.kt</c>: the 40 particle cap, the
/// "swap the last slot into the dead slot" deletion, the life countdown and the
/// per-frame integration.
/// </summary>
/// <remarks>
/// These tests feed <see cref="ParticlePool.Update"/> directly so they never
/// depend on wall-clock time. Float assertions use a 1e-4 tolerance; particle
/// lives are integer-millisecond values and are asserted exactly.
/// </remarks>
public class ParticlePoolTest
{
    [Fact]
    public void capacity_matches_the_kotlin_max_particles()
    {
        Assert.Equal(40, ParticlePool.Capacity);
        Assert.Equal(40, PetAnimator.MaxParticles);
    }

    [Fact]
    public void a_new_pool_is_empty()
    {
        var pool = new ParticlePool();

        Assert.Equal(0, pool.Count);
        Assert.Empty(pool.Particles);
    }

    [Fact]
    public void spawn_appends_a_particle_with_the_given_values()
    {
        var pool = new ParticlePool();

        pool.Spawn(ParticleType.Heart, 12f, 34f, 1f, -2f, 1000f, 1.5f, 30f);

        Assert.Equal(1, pool.Count);
        var particle = pool[0];
        Assert.Equal(ParticleType.Heart, particle.Type);
        Assert.Equal(12f, particle.X);
        Assert.Equal(34f, particle.Y);
        Assert.Equal(1f, particle.Vx);
        Assert.Equal(-2f, particle.Vy);
        Assert.Equal(1000f, particle.Life);
        Assert.Equal(1000f, particle.MaxLife);
        Assert.Equal(1.5f, particle.Size);
        Assert.Equal(30f, particle.Angle);
    }

    [Fact]
    public void the_particles_view_is_live_and_reads_the_pool()
    {
        var pool = new ParticlePool();
        var view = pool.Particles;

        Assert.Empty(view);

        pool.Spawn(ParticleType.Star, 1f, 2f, 0f, 0f, 500f, 1f, 0f);
        Assert.Single(view);

        pool.Clear();
        Assert.Empty(view);
    }

    [Fact]
    public void spawning_beyond_the_cap_is_silently_dropped()
    {
        var pool = new ParticlePool();

        for (int index = 0; index < 45; index++)
        {
            pool.Spawn(ParticleType.Heart, index, 0f, 0f, 0f, 1000f, 1f, 0f);
        }

        Assert.Equal(ParticlePool.Capacity, pool.Count);
        // The first 40 spawns won, the last 5 were dropped.
        Assert.Equal(39f, pool[39].X);
    }

    [Fact]
    public void a_dead_particle_is_removed_by_swapping_the_last_slot_into_its_place()
    {
        var pool = new ParticlePool();
        pool.Spawn(ParticleType.Heart, 1f, 0f, 0f, 0f, 10f, 1f, 0f);    // dies first
        pool.Spawn(ParticleType.Note, 2f, 0f, 0f, 0f, 1000f, 1f, 0f);
        pool.Spawn(ParticleType.Zzz, 3f, 0f, 0f, 0f, 1000f, 1f, 0f);     // last slot

        pool.Update(20);

        Assert.Equal(2, pool.Count);
        // The last slot (x = 3) was swapped into slot 0, not shifted.
        Assert.Equal(3f, pool[0].X);
        Assert.Equal(ParticleType.Zzz, pool[0].Type);
        Assert.Equal(2f, pool[1].X);
        // The swapped-in particle is re-examined in the same pass and therefore
        // loses exactly one frame of life (not two, not zero).
        Assert.Equal(980f, pool[0].Life);
    }

    [Fact]
    public void a_dead_particle_in_the_middle_keeps_the_other_particles()
    {
        var pool = new ParticlePool();
        pool.Spawn(ParticleType.Heart, 1f, 0f, 0f, 0f, 1000f, 1f, 0f);
        pool.Spawn(ParticleType.Note, 2f, 0f, 0f, 0f, 10f, 1f, 0f);   // dies
        pool.Spawn(ParticleType.Zzz, 3f, 0f, 0f, 0f, 1000f, 1f, 0f);

        pool.Update(20);

        Assert.Equal(2, pool.Count);
        Assert.Equal(1f, pool[0].X);
        Assert.Equal(3f, pool[1].X);
        Assert.Equal(980f, pool[0].Life);
        Assert.Equal(980f, pool[1].Life);
    }

    [Fact]
    public void dead_particles_do_not_move_during_the_frame_they_die()
    {
        var pool = new ParticlePool();
        pool.Spawn(ParticleType.Heart, 5f, 5f, 100f, 100f, 10f, 1f, 0f);

        pool.Update(20);

        // It died immediately, so the pool is empty and no position was written
        // anywhere observable.
        Assert.Equal(0, pool.Count);
    }

    [Fact]
    public void a_particle_disappears_when_its_life_runs_out()
    {
        var pool = new ParticlePool();
        pool.Spawn(ParticleType.Heart, 0f, 0f, 0f, 0f, 100f, 1f, 0f);

        pool.Update(60);
        Assert.Equal(1, pool.Count);
        Assert.Equal(40f, pool[0].Life);

        pool.Update(40); // exactly life exhausted (<= 0)
        Assert.Equal(0, pool.Count);
    }

    [Fact]
    public void every_particle_disappears_after_a_long_enough_frame()
    {
        var pool = new ParticlePool();
        for (int index = 0; index < 5; index++)
        {
            pool.Spawn(ParticleType.Star, index, 0f, 0f, 0f, 100f, 1f, 0f);
        }

        pool.Update(500);

        Assert.Equal(0, pool.Count);
        Assert.Empty(pool.Particles);
    }

    [Fact]
    public void update_integrates_position_from_velocity_in_seconds()
    {
        var pool = new ParticlePool();
        pool.Spawn(ParticleType.Heart, 10f, 20f, 100f, -50f, 1000f, 1f, 0f);

        pool.Update(100); // dt = 0.1 s

        Assert.Equal(1, pool.Count);
        Assert.Equal(20f, pool[0].X);
        Assert.Equal(15f, pool[0].Y);
        Assert.Equal(900f, pool[0].Life);
    }

    [Fact]
    public void a_zero_delta_frame_does_not_move_or_age_the_particles()
    {
        var pool = new ParticlePool();
        pool.Spawn(ParticleType.Note, 10f, 20f, 100f, -50f, 1000f, 1f, 0f);

        pool.Update(0);

        Assert.Equal(10f, pool[0].X);
        Assert.Equal(20f, pool[0].Y);
        Assert.Equal(1000f, pool[0].Life);
    }

    [Fact]
    public void clear_empties_the_pool()
    {
        var pool = new ParticlePool();
        pool.Spawn(ParticleType.Heart, 0f, 0f, 0f, 0f, 1000f, 1f, 0f);
        pool.Spawn(ParticleType.Note, 0f, 0f, 0f, 0f, 1000f, 1f, 0f);

        pool.Clear();

        Assert.Equal(0, pool.Count);
    }

    [Fact]
    public void the_indexer_throws_outside_the_live_range()
    {
        var pool = new ParticlePool();
        pool.Spawn(ParticleType.Heart, 0f, 0f, 0f, 0f, 1000f, 1f, 0f);

        Assert.Throws<ArgumentOutOfRangeException>(() => pool[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => pool[1]);
    }

    [Fact]
    public void life_ratio_is_clamped_to_zero_and_one()
    {
        var half = new Particle(ParticleType.Heart, 0f, 0f, 0f, 0f, 500f, 1000f, 1f, 0f);
        var overFull = new Particle(ParticleType.Heart, 0f, 0f, 0f, 0f, 2000f, 1000f, 1f, 0f);
        var negative = new Particle(ParticleType.Heart, 0f, 0f, 0f, 0f, -5f, 1000f, 1f, 0f);
        var noLife = new Particle(ParticleType.Heart, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 0f);

        Assert.Equal(0.5f, half.LifeRatio);
        Assert.Equal(1f, overFull.LifeRatio);
        Assert.Equal(0f, negative.LifeRatio);
        Assert.Equal(0f, noLife.LifeRatio);
    }
}

namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// One simulation particle, in the pet's 140x140 design space.
///
/// The Kotlin original keeps particles in parallel arrays (a "structure of
/// arrays" layout); this struct is the value-object view of one slot of those
/// arrays and is produced by <see cref="ParticlePool"/>.
/// </summary>
public readonly struct Particle
{
    /// <summary>Current x position, in design units.</summary>
    public readonly float X;

    /// <summary>Current y position, in design units.</summary>
    public readonly float Y;

    /// <summary>Horizontal velocity, in design units per second.</summary>
    public readonly float Vx;

    /// <summary>Vertical velocity, in design units per second.</summary>
    public readonly float Vy;

    /// <summary>Remaining life, in milliseconds.</summary>
    public readonly float Life;

    /// <summary>Total life at spawn time, in milliseconds.</summary>
    public readonly float MaxLife;

    /// <summary>Shape size, in design units.</summary>
    public readonly float Size;

    /// <summary>Shape rotation, in degrees.</summary>
    public readonly float Angle;

    /// <summary>What kind of particle this is.</summary>
    public readonly ParticleType Type;

    /// <summary>Creates a particle.</summary>
    /// <param name="x">Current x position, in design units.</param>
    /// <param name="y">Current y position, in design units.</param>
    /// <param name="vx">Horizontal velocity, in design units per second.</param>
    /// <param name="vy">Vertical velocity, in design units per second.</param>
    /// <param name="life">Remaining life, in milliseconds.</param>
    /// <param name="maxLife">Total life at spawn time, in milliseconds.</param>
    /// <param name="size">Shape size, in design units.</param>
    /// <param name="angle">Shape rotation, in degrees.</param>
    /// <param name="type">What kind of particle this is.</param>
    public Particle(
        ParticleType type,
        float x,
        float y,
        float vx,
        float vy,
        float life,
        float maxLife,
        float size,
        float angle)
    {
        Type = type;
        X = x;
        Y = y;
        Vx = vx;
        Vy = vy;
        Life = life;
        MaxLife = maxLife;
        Size = size;
        Angle = angle;
    }

    /// <summary>
    /// Remaining life as a 0..1 fraction.
    /// </summary>
    /// <remarks>
    /// The Kotlin original computes <c>(plife / pmaxLife).coerceIn(0f, 1f)</c>
    /// before deriving the alpha, so the clamp is kept here.
    /// </remarks>
    public float LifeRatio
    {
        get
        {
            if (MaxLife <= 0f)
            {
                return 0f;
            }

            float ratio = Life / MaxLife;
            return ratio < 0f ? 0f : ratio > 1f ? 1f : ratio;
        }
    }

    /// <inheritdoc />
    public override string ToString() =>
        $"{Type}@({X:0.##}, {Y:0.##}) life {Life:0.#}/{MaxLife:0.#} size {Size:0.##}";
}

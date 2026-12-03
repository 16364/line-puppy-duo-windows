namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// The five kinds of particle the pet can emit.
///
/// The numeric values match the Kotlin constants
/// (<c>PARTICLE_HEART = 0</c> ... <c>PARTICLE_STAR = 4</c>) so a future
/// persistence layer can keep the same encoding.
/// </summary>
public enum ParticleType
{
    /// <summary>A little heart that flutters upwards (happy / signature / wave / laugh).</summary>
    Heart = 0,

    /// <summary>A music note that drifts upwards while eating.</summary>
    Note = 1,

    /// <summary>A "Z" that rises slowly while the pet sleeps.</summary>
    Zzz = 2,

    /// <summary>A smoke puff of the character-switch "poof" effect.</summary>
    Smoke = 3,

    /// <summary>A four-point twinkle used by the jump / spin reactions.</summary>
    Star = 4,
}

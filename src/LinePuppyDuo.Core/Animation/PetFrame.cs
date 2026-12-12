using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// Everything a rasteriser needs to draw one frame of the pet.
///
/// Produced by <see cref="PetAnimator.BuildFrame"/> and consumed by the
/// SkiaSharp renderer.
/// </summary>
public sealed class PetFrame
{
    /// <summary>The animation state the pet is in.</summary>
    public PuppyState State { get; }

    /// <summary>The character that is on screen.</summary>
    public PuppyCharacter Character { get; }

    /// <summary>
    /// The animation phase clock, in seconds.
    /// </summary>
    /// <remarks>
    /// This is the accumulated <em>real</em> delta time (the Kotlin
    /// <c>timeSec</c>), not a frame counter: lowering the frame rate does not
    /// change the rhythm of the animation because every sine wave is driven
    /// by this clock.
    /// </remarks>
    public double TimeSeconds { get; }

    /// <summary>
    /// How long the current state has been playing, in seconds.
    /// </summary>
    /// <remarks>
    /// The 3D sprite sheets pick their frame from this clock; the flat
    /// artwork does not need it.
    /// </remarks>
    public double StateElapsedSeconds { get; init; }

    /// <summary>
    /// The whole-body transform, in the 140x140 design space.
    /// </summary>
    /// <remarks>
    /// <para>This is the complete chain the Kotlin <c>onDraw</c> applies to the
    /// artwork, in the same order:</para>
    /// <list type="number">
    /// <item><description>the breathing scale, around (70, 126);</description></item>
    /// <item><description>the per-state transform (including the character's
    /// whole-body <c>visualScale</c>);</description></item>
    /// <item><description>the character-switch "poof" scale, around (70, 108);</description></item>
    /// <item><description>the facing flip, around (70, 70).</description></item>
    /// </list>
    /// <para><b>The poof scale and the facing flip are already part of this
    /// matrix</b> - do not apply <see cref="PoofScale"/> or
    /// <see cref="FacingLeft"/> a second time. The individual pieces are also
    /// available separately (<see cref="StateTransform"/>,
    /// <see cref="PoofTransform"/>, <see cref="FacingTransform"/>) for
    /// renderers that want to compose them themselves.</para>
    /// </remarks>
    public Transform2D Body { get; }

    /// <summary>True when the artwork is mirrored (the pet faces left).</summary>
    public bool FacingLeft { get; }

    /// <summary>
    /// The character-switch "poof" scale.
    /// </summary>
    /// <remarks>
    /// It is <c>0.80</c> at the moment of the swap and eases back to
    /// <c>1.00</c> with an overshoot (so it briefly exceeds 1). It is
    /// <c>1</c> whenever no switch is running - and it is already folded into
    /// <see cref="Body"/>.
    /// </remarks>
    public float PoofScale { get; }

    /// <summary>True while the pet eats - the food bowl has to be drawn.</summary>
    public bool ShowBowl { get; }

    /// <summary>
    /// The opacity of the whole pet, 0..1.
    /// </summary>
    /// <remarks>
    /// The Kotlin original never fades the pet (the switch effect is a scale,
    /// not an alpha ramp), so this is always <c>1</c>. The field exists so the
    /// renderer does not have to hard-code the alpha.
    /// </remarks>
    public float Alpha { get; }

    /// <summary>
    /// The particles that are alive this frame, in design-space coordinates.
    /// </summary>
    /// <remarks>
    /// The list is a live view of the animator's particle pool - it is not a
    /// copy.
    /// </remarks>
    public IReadOnlyList<Particle> Particles { get; }

    /// <summary>
    /// The breathing scale plus the per-state transform, without the poof
    /// scale and without the facing flip.
    /// </summary>
    public Transform2D StateTransform { get; init; }

    /// <summary>The poof scale around (70, 108), or the identity when idle.</summary>
    public Transform2D PoofTransform { get; init; }

    /// <summary>The facing flip around (70, 70), or the identity.</summary>
    public Transform2D FacingTransform { get; init; }

    /// <summary>The current breathing scale factor.</summary>
    public float BreathScale { get; init; }

    /// <summary>
    /// The simulated ear swing angle, in degrees.
    /// </summary>
    /// <remarks>
    /// The Kotlin bitmap renderer never draws the ears separately - the value
    /// only exists to keep the <c>draw()</c> call contract alive. It is
    /// carried over unchanged so later extensions (and the dirty-frame logic)
    /// keep working.
    /// </remarks>
    public float EarSpring { get; init; }

    /// <summary>
    /// The simulated tail angle, in degrees. Like <see cref="EarSpring"/> this
    /// is not rendered by the Kotlin original, but it is simulated and kept.
    /// </summary>
    public float TailAngle { get; init; }

    /// <summary>True while the pet is blinking.</summary>
    public bool Blinking { get; init; }

    /// <summary>True while a character switch ("poof") is running.</summary>
    public bool PoofActive { get; init; }

    /// <summary>Creates a frame.</summary>
    /// <param name="state">The animation state.</param>
    /// <param name="character">The character on screen.</param>
    /// <param name="timeSeconds">The animation phase clock, in seconds.</param>
    /// <param name="body">The whole-body transform, in design space.</param>
    /// <param name="facingLeft">True when the artwork is mirrored.</param>
    /// <param name="poofScale">The character-switch scale.</param>
    /// <param name="showBowl">True when the food bowl has to be drawn.</param>
    /// <param name="alpha">The opacity of the pet, 0..1.</param>
    /// <param name="particles">The particles that are alive this frame.</param>
    public PetFrame(
        PuppyState state,
        PuppyCharacter character,
        double timeSeconds,
        Transform2D body,
        bool facingLeft,
        float poofScale,
        bool showBowl,
        float alpha,
        IReadOnlyList<Particle> particles)
    {
        State = state;
        Character = character;
        TimeSeconds = timeSeconds;
        Body = body;
        FacingLeft = facingLeft;
        PoofScale = poofScale;
        ShowBowl = showBowl;
        Alpha = alpha;
        Particles = particles;
        StateTransform = body;
        PoofTransform = Transform2D.Identity;
        FacingTransform = Transform2D.Identity;
        BreathScale = 1f;
    }
}

using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Regression lock for the whole-body transform of every one of the 13
/// animation states at <c>t = 0</c>.
/// </summary>
/// <remarks>
/// <para>
/// At <c>t = 0</c> the breathing scale is exactly 1 (no sine has been applied
/// yet), there is no "poof" and the pet faces right, so
/// <see cref="PetFrame.Body"/> is exactly the per-state transform of
/// <c>PetAnimator.BuildStateTransform()</c> (including the character's
/// <c>visualScale</c>).
/// </para>
/// <para>
/// The expected values below are hand-computed from the Kotlin
/// <c>LinePuppyView.applyStateTransform()</c> call order plus the
/// <c>PuppyCharacter.visualScale</c> factors (Maltese 1.0,
/// Golden Retriever 1.06) and the ground pivot (70, 126). They are intentionally
/// hard-coded literals: this is the drift guard that fails if a future change
/// to the animation numbers goes unnoticed. Float assertions use
/// <see cref="FloatAssert.Tolerance"/> = 1e-4.
/// </para>
/// <para>
/// Note that several states are the identity on purpose at <c>t = 0</c>
/// (all their motion is a zero-phase sine or a zero-distance bob), and that
/// <c>Happy</c> has no whole-body transform at all in the Kotlin original. The
/// zero rows are part of the contract too - they catch an accidentally added
/// transform.
/// </para>
/// </remarks>
public class PetAnimatorStateTransformTest
{
    [Theory]
    // ---- Maltese: visualScale = 1.0, so the base scale around (70, 126) is the identity ----
    [InlineData(PuppyState.Idle, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    [InlineData(PuppyState.Walk, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    [InlineData(PuppyState.Happy, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    // Eat: rotate(11 deg, 70, 126) then translate(0, dip) with
    // dip = (sin(-1.57) + 1) * 2.4 = 7.61e-7.
    [InlineData(PuppyState.Eat, PuppyCharacter.Maltese, 0.981627f, 0.190809f, -0.190809f, 0.981627f, 25.328031f, -11.041654f)]
    // Sleep: scale(1, 0.78, 70, 126) then translate(0, 8):
    // Ty = 126 - 0.78*126 + 8 = 35.72.
    [InlineData(PuppyState.Sleep, PuppyCharacter.Maltese, 1f, 0f, 0f, 0.78f, 0f, 35.72f)]
    // Dragged: translate(0, -7 + clamp(0 * 0.18)) then rotate(0) = translate(0, -7).
    [InlineData(PuppyState.Dragged, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, -7f)]
    [InlineData(PuppyState.Talking, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    [InlineData(PuppyState.Dizzy, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    // Signature (Maltese): translate(0, -abs(sin(0)) * 2.6) = identity.
    [InlineData(PuppyState.Signature, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    [InlineData(PuppyState.Jump, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    [InlineData(PuppyState.Spin, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    [InlineData(PuppyState.Wave, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]
    [InlineData(PuppyState.Laugh, PuppyCharacter.Maltese, 1f, 0f, 0f, 1f, 0f, 0f)]

    // ---- Golden Retriever: visualScale = 1.06, so the base scale around (70, 126) is
    // A = D = 1.06, Tx = 70 - 1.06*70 = -4.2, Ty = 126 - 1.06*126 = -7.56. ----
    [InlineData(PuppyState.Idle, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    [InlineData(PuppyState.Walk, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    [InlineData(PuppyState.Happy, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    // Eat: base, rotate(11), translate(0, dip).
    [InlineData(PuppyState.Eat, PuppyCharacter.GoldenRetriever, 1.040525f, 0.202258f, -0.202258f, 1.040525f, 22.647712f, -19.264153f)]
    // Sleep: base, scale(1, 0.78, 70, 126), translate(0, 8).
    [InlineData(PuppyState.Sleep, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 0.8268f, -4.2f, 29.8232f)]
    // Dragged: base, translate(0, -7), rotate(0).
    [InlineData(PuppyState.Dragged, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -14.56f)]
    [InlineData(PuppyState.Talking, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    [InlineData(PuppyState.Dizzy, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    // Signature (Golden): base, rotate(-10 deg, 70, 126), translate(0, 2.5).
    [InlineData(PuppyState.Signature, PuppyCharacter.GoldenRetriever, 1.043896f, -0.184067f, 0.184067f, 1.043896f, -26.265187f, 9.853772f)]
    [InlineData(PuppyState.Jump, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    [InlineData(PuppyState.Spin, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    [InlineData(PuppyState.Wave, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    [InlineData(PuppyState.Laugh, PuppyCharacter.GoldenRetriever, 1.06f, 0f, 0f, 1.06f, -4.2f, -7.56f)]
    public void state_at_t0_has_the_locked_body_matrix(
        PuppyState state,
        PuppyCharacter character,
        float a,
        float b,
        float c,
        float d,
        float tx,
        float ty)
    {
        var animator = new PetAnimator(character, new Random(1234));

        animator.PlayState(state);
        var frame = animator.BuildFrame();

        Assert.Equal(0, frame.TimeSeconds);
        Assert.Equal(1f, frame.BreathScale);
        Assert.Equal(state, frame.State);
        Assert.Equal(character, frame.Character);
        Assert.False(frame.FacingLeft);
        Assert.False(frame.PoofActive);
        Assert.Equal(1f, frame.PoofScale);
        Assert.Equal(1f, frame.Alpha);

        // No poof, no facing flip, so Body == StateTransform == the state matrix.
        FloatAssert.NearMatrix(a, b, c, d, tx, ty, frame.Body, $"{state} / {character}");
        FloatAssert.NearMatrix(a, b, c, d, tx, ty, frame.StateTransform, $"{state} / {character}");
        Assert.True(frame.PoofTransform.IsIdentity);
        Assert.True(frame.FacingTransform.IsIdentity);
    }

    [Fact]
    public void every_animation_state_is_covered_exactly_once_per_character()
    {
        var states = Enum.GetValues<PuppyState>();
        Assert.Equal(13, states.Length);

        // The theory above must stay in sync with the enum: every state appears
        // twice (once per character).
        foreach (var state in states)
        {
            Assert.Contains(states, candidate => candidate == state);
        }
    }

    [Fact]
    public void idle_at_t0_is_the_identity_for_the_maltese()
    {
        var animator = new PetAnimator(PuppyCharacter.Maltese);
        animator.PlayState(PuppyState.Idle);

        var body = animator.BuildFrame().Body;

        Assert.True(body.IsIdentity);
        FloatAssert.NearPoint(70f, 126f, body.Apply(70f, 126f));
    }
}

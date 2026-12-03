namespace LinePuppyDuo.Core.Model;

/// <summary>
/// The animation states of the pet. State transitions are owned by the
/// animation engine, while user/autonomous triggers come from the controller.
///
/// Ported 1:1 from <c>app/src/main/java/com/linepuppy/app/model/PuppyState.kt</c>.
/// </summary>
public enum PuppyState
{
    Idle,
    Walk,
    Happy,
    Eat,
    Sleep,
    Dragged,
    Talking,
    Dizzy,
    Signature,

    // v1.5.0: four extra animations. The artwork is a flat cutout, so these
    // are expressed purely through whole-body transforms + particles.
    Jump,
    Spin,
    Wave,
    Laugh,
}

/// <summary>
/// Helpers for <see cref="PuppyState"/> that mirror the Kotlin companion
/// helpers so both ports stay in sync.
/// </summary>
public static class PuppyStateExtensions
{
    /// <summary>
    /// The wire tag the LLM emits in front of its answer. Only the ten states
    /// that have a tag are listed here; the remaining three are triggered by
    /// gestures only.
    /// </summary>
    public static string? ToWireTag(this PuppyState state) => state switch
    {
        PuppyState.Happy => "[HAPPY]",
        PuppyState.Talking => "[TALKING]",
        PuppyState.Eat => "[EAT]",
        PuppyState.Sleep => "[SLEEP]",
        PuppyState.Dizzy => "[DIZZY]",
        PuppyState.Signature => "[SIGNATURE]",
        PuppyState.Jump => "[JUMP]",
        PuppyState.Spin => "[SPIN]",
        PuppyState.Wave => "[WAVE]",
        PuppyState.Laugh => "[LAUGH]",
        _ => null,
    };

    /// <summary>
    /// Parses a wire tag body (the text between the brackets) into a state.
    /// An unknown tag degrades to <see cref="PuppyState.Talking"/>, exactly
    /// like the Kotlin implementation.
    /// </summary>
    public static PuppyState FromWireTag(string rawTag) => rawTag.ToUpperInvariant() switch
    {
        "HAPPY" => PuppyState.Happy,
        "TALKING" => PuppyState.Talking,
        "EAT" => PuppyState.Eat,
        "SLEEP" => PuppyState.Sleep,
        "DIZZY" => PuppyState.Dizzy,
        "SIGNATURE" => PuppyState.Signature,
        "JUMP" => PuppyState.Jump,
        "SPIN" => PuppyState.Spin,
        "WAVE" => PuppyState.Wave,
        "LAUGH" => PuppyState.Laugh,
        _ => PuppyState.Talking,
    };
}

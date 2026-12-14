using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.App;

/// <summary>
/// How a start request ended.
/// </summary>
public enum PetStartOutcome
{
    /// <summary>The pet was not on the screen and is now.</summary>
    Started,

    /// <summary>The pet was already on the screen; nothing was changed.</summary>
    AlreadyRunning,

    /// <summary>
    /// The overlay had died - its render thread was gone and the window with
    /// it - and had to be rebuilt.
    /// </summary>
    Rebuilt,

    /// <summary>The pet was disposed and cannot be started any more.</summary>
    Unavailable,
}

/// <summary>
/// What the control panel needs from the desktop pet.
/// </summary>
/// <remarks>
/// The panel used to talk to the concrete <see cref="DesktopPet"/>, which made
/// it impossible to test: every test would have had to create real layered
/// windows on the machine's desktop. The interface keeps the panel honest
/// about the one thing that matters - whether the pet is on the screen - and
/// lets the tests drive that state directly.
/// </remarks>
public interface IPetOverlay
{
    /// <summary>True while the pet is on the screen.</summary>
    bool IsRunning { get; }

    /// <summary>The character the pet currently shows.</summary>
    PuppyCharacter Character { get; }

    /// <summary>The animation the pet is currently playing.</summary>
    PuppyState State { get; }

    /// <summary>Whether the pet is drawn with the 3D sprite sheets.</summary>
    bool Use3DArtwork { get; set; }

    /// <summary>Size of the pet, as a multiplier of the 140dp design size.</summary>
    float SizeScale { get; set; }

    /// <summary>Opacity of the pet window, 0.3 - 1.0.</summary>
    float Opacity { get; set; }

    /// <summary>Puts the pet on the screen.</summary>
    /// <returns>What the request did.</returns>
    PetStartOutcome Start();

    /// <summary>Takes the pet off the screen.</summary>
    void Stop();

    /// <summary>Sets the character without the "poof" effect.</summary>
    /// <param name="character">The character that has to be on screen.</param>
    void SetCharacter(PuppyCharacter character);

    /// <summary>Switches to the other character, with the "poof" effect.</summary>
    void SwitchCharacter();

    /// <summary>Switches to a specific character, with the "poof" effect.</summary>
    /// <param name="character">The character that has to be on screen.</param>
    void SwitchTo(PuppyCharacter character);

    /// <summary>Raised on the UI thread when the pet reports something.</summary>
    event Action<string>? Notice;

    /// <summary>Plays one of the 13 animations.</summary>
    /// <param name="state">The animation.</param>
    void Preview(PuppyState state);
}

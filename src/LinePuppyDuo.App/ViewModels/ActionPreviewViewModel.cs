using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// One entry of the 13-cell action preview grid.
/// </summary>
/// <remarks>
/// The panel shows every <see cref="PuppyState"/> as a button; clicking it
/// asks the overlay to play that animation. Unlike the Kotlin chips (which
/// only trigger an animation), the preview cell stays highlighted while its
/// animation is the one the pet is playing.
/// </remarks>
public sealed class ActionPreviewViewModel : ObservableObject
{
    private bool _isCurrent;

    /// <summary>Creates a preview cell.</summary>
    /// <param name="state">The animation state.</param>
    /// <param name="label">The Chinese label.</param>
    /// <param name="emoji">The plain-text glyph used as the cell icon.</param>
    /// <param name="shortcut">The keyboard shortcut shown on the cell.</param>
    public ActionPreviewViewModel(PuppyState state, string label, string emoji, string shortcut)
    {
        State = state;
        Label = label;
        Emoji = emoji;
        Shortcut = shortcut;
    }

    /// <summary>The animation state the cell plays.</summary>
    public PuppyState State { get; }

    /// <summary>Chinese label, e.g. 待机.</summary>
    public string Label { get; }

    /// <summary>The glyph shown above the label.</summary>
    public string Emoji { get; }

    /// <summary>
    /// Keyboard shortcut of the cell. The overlay uses one digit per state, so
    /// pressing the same digit on the desktop has the same effect.
    /// </summary>
    public string Shortcut { get; }

    /// <summary>The wire tag, or <see langword="null"/> for gesture-only states.</summary>
    public string WireTag => State.ToWireTag() ?? "—";

    /// <summary>Tooltip: label, English name and wire tag.</summary>
    public string ToolTip => $"{Label} · {State} · 标签 {WireTag}";

    /// <summary>True while this animation is the one the pet is playing.</summary>
    public bool IsCurrent
    {
        get => _isCurrent;
        set => SetProperty(ref _isCurrent, value);
    }
}

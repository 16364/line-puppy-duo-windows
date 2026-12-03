using System.Windows.Media.Imaging;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// Presentation data of one character card (used by the "桌宠" and "关于"
/// tabs).
/// </summary>
/// <remarks>
/// The texts come straight from <c>PuppyCharacterInfo</c> so both ports show
/// the very same copy. The artwork is decoded from the embedded PNG of
/// <c>LinePuppyDuo.Rendering</c> through the same loader the overlay uses.
/// </remarks>
public sealed class CharacterCardViewModel : ObservableObject
{
    private bool _isSelected;

    /// <summary>Creates the card data of one character.</summary>
    /// <param name="character">The character.</param>
    /// <param name="accentBrushKey">Resource key of the card accent colour.</param>
    /// <param name="portrait">The decoded portrait, or <c>null</c> when the artwork could not be loaded.</param>
    public CharacterCardViewModel(
        Core.Model.PuppyCharacter character,
        string accentBrushKey,
        BitmapImage? portrait)
    {
        Character = character;
        AccentBrushKey = accentBrushKey;
        Portrait = portrait;
    }

    /// <summary>The character this card describes.</summary>
    public Core.Model.PuppyCharacter Character { get; }

    /// <summary>Name, e.g. 马尔济斯.</summary>
    public string Label => Core.Model.PuppyCharacterInfo.Label(Character);

    /// <summary>One-line hook, e.g. 纯白 · 举黄花的小可爱.</summary>
    public string Tagline => Core.Model.PuppyCharacterInfo.Tagline(Character);

    /// <summary>One sentence of personality.</summary>
    public string Persona => Core.Model.PuppyCharacterInfo.Persona(Character);

    /// <summary>Personality chips.</summary>
    public IReadOnlyList<string> Traits => Core.Model.PuppyCharacterInfo.Traits(Character);

    /// <summary>The signature move.</summary>
    public string Signature => Core.Model.PuppyCharacterInfo.Signature(Character);

    /// <summary>What the character likes.</summary>
    public string Like => Core.Model.PuppyCharacterInfo.Like(Character);

    /// <summary>How the character sounds.</summary>
    public string Voice => Core.Model.PuppyCharacterInfo.Voice(Character);

    /// <summary>Resource key of the card accent colour.</summary>
    public string AccentBrushKey { get; }

    /// <summary>The decoded portrait, or <c>null</c>.</summary>
    public BitmapImage? Portrait { get; }

    /// <summary>True when a portrait could be decoded.</summary>
    public bool HasPortrait => Portrait is not null;

    /// <summary>Accessible text of the portrait.</summary>
    public string PortraitAlt => $"{Label} 的形象";

    /// <summary>True when this is the character currently on the desktop.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(SelectionText));
            }
        }
    }

    /// <summary>"当前出战" / "点击切换".</summary>
    public string SelectionText => _isSelected ? "当前出战" : "点击切换";

    /// <summary>The emoji badge used when the artwork could not be decoded.</summary>
    public string Badge => Character == Core.Model.PuppyCharacter.Maltese ? "🐶" : "🐕";
}

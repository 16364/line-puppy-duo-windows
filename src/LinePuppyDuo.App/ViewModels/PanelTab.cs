using System.Windows.Media.Imaging;
using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// One of the surfaces the control panel can render.
/// </summary>
public enum PanelTab
{
    /// <summary>「桌宠」: characters, run control, sliders, action preview.</summary>
    Pet,

    /// <summary>「API 配置」: endpoint, key, model presets, personas.</summary>
    Api,

    /// <summary>「关于」: version, characters, abilities, privacy, licence.</summary>
    About,
}

/// <summary>
/// Severity of a toast shown at the bottom of the panel.
/// </summary>
public enum NoticeKind
{
    /// <summary>Plain information.</summary>
    Info,

    /// <summary>The action succeeded.</summary>
    Success,

    /// <summary>The action failed, but in a recoverable way.</summary>
    Warning,

    /// <summary>The action failed and needs the user's attention.</summary>
    Error,
}

/// <summary>A one-line toast shown above the status bar.</summary>
public sealed class StatusNotice
{
    /// <summary>Creates a toast.</summary>
    /// <param name="kind">The severity.</param>
    /// <param name="text">The message.</param>
    public StatusNotice(NoticeKind kind, string text)
    {
        Kind = kind;
        Text = text;
    }

    /// <summary>The severity.</summary>
    public NoticeKind Kind { get; }

    /// <summary>The message.</summary>
    public string Text { get; }
}

/// <summary>Where the connection test stands (Kotlin: <c>ConnectionTestState</c>).</summary>
public enum ConnectionTestPhase
{
    /// <summary>Not run yet, or the inputs were edited since the last run.</summary>
    Idle,

    /// <summary>A request is in flight.</summary>
    Testing,

    /// <summary>The model answered.</summary>
    Success,

    /// <summary>The request failed.</summary>
    Failure,
}

/// <summary>
/// Bundle of things that are <em>views</em> rather than models: decoded
/// bitmaps. Kept in one optional record so a view model can still be built
/// (and unit tested) without a UI thread.
/// </summary>
/// <param name="MaltesePortrait">Portrait of the Maltese, or <c>null</c>.</param>
/// <param name="GoldenPortrait">Portrait of the golden retriever, or <c>null</c>.</param>
public sealed record CharacterArtwork(BitmapImage? MaltesePortrait, BitmapImage? GoldenPortrait)
{
    /// <summary>An empty set of artwork.</summary>
    public static CharacterArtwork None { get; } = new(null, null);

    /// <summary>Returns the portrait of <paramref name="character"/>.</summary>
    /// <param name="character">The character.</param>
    public BitmapImage? For(PuppyCharacter character) =>
        character == PuppyCharacter.Maltese ? MaltesePortrait : GoldenPortrait;
}

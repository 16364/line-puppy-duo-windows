using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Chat;

/// <summary>
/// How the chat layer shows what happens to the user.
/// </summary>
/// <remarks>
/// <para>The Android original drives the bubble and the animator directly
/// from inside <c>PetOverlayService</c>, which makes the chat flow impossible
/// to unit test. This interface is the seam: the core decides <em>what</em>
/// to show, and the platform decides <em>how</em>.</para>
/// </remarks>
public interface IChatPresenter
{
    /// <summary>
    /// Shows a line of text in the speech bubble.
    /// </summary>
    /// <param name="text">The text to show.</param>
    /// <param name="streaming">
    /// True while the text is still growing, so the bubble replaces the
    /// typewriter text instead of restarting it.
    /// </param>
    void ShowText(string text, bool streaming);

    /// <summary>
    /// Plays one of the pet's animations - used for the emotion tag the model
    /// puts in front of its answer.
    /// </summary>
    /// <param name="state">The animation to play.</param>
    void PlayState(PuppyState state);
}

/// <summary>
/// A presenter that throws everything away; useful for tests and for the
/// "no pet is running" case.
/// </summary>
public sealed class NullChatPresenter : IChatPresenter
{
    /// <summary>The shared instance.</summary>
    public static NullChatPresenter Instance { get; } = new();

    /// <inheritdoc />
    public void ShowText(string text, bool streaming)
    {
    }

    /// <inheritdoc />
    public void PlayState(PuppyState state)
    {
    }
}

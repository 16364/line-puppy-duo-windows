namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// One row of the「操作说明」card: a gesture and what it does.
/// </summary>
public sealed class GestureHint
{
    /// <summary>Creates a hint.</summary>
    /// <param name="gesture">The gesture, e.g. 单击.</param>
    /// <param name="effect">What the pet does.</param>
    public GestureHint(string gesture, string effect)
    {
        Gesture = gesture;
        Effect = effect;
    }

    /// <summary>The gesture name.</summary>
    public string Gesture { get; }

    /// <summary>What it does.</summary>
    public string Effect { get; }
}

/// <summary>
/// One row of a「它能做什么」style list.
/// </summary>
public sealed class FeatureItem
{
    /// <summary>Creates a list item.</summary>
    /// <param name="title">The short title.</param>
    /// <param name="detail">The one-line explanation.</param>
    public FeatureItem(string title, string detail)
    {
        Title = title;
        Detail = detail;
    }

    /// <summary>The short title.</summary>
    public string Title { get; }

    /// <summary>The one-line explanation.</summary>
    public string Detail { get; }
}

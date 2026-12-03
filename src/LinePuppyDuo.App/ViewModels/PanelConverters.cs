using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using LinePuppyDuo.App.ViewModels;
using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.App;

/// <summary>
/// Turns a resource key (a <see cref="string"/>) into the brush the window
/// resource dictionary defines under that name.
/// </summary>
/// <remarks>
/// The view models only publish <em>keys</em> such as
/// <c>PuppySuccessSurfaceBrush</c>; looking them up in XAML keeps the palette
/// in one place (<c>MainWindow.xaml</c>) instead of duplicating colours in C#.
/// A missing key yields the fallback brush instead of an exception.
/// <para>
/// The palette lives in the <em>window's</em> resource dictionary, so the
/// window has to be searched as well - looking only at the application
/// resources found nothing and turned every one of those elements into an
/// invisible, transparent one.
/// </para>
/// </remarks>
public sealed class BrushKeyConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value as string;
        if (!string.IsNullOrEmpty(key) && Application.Current is { } app)
        {
            if (TryFind(app.Resources, key!, out var brush) && brush is not null)
            {
                return brush;
            }

            // The palette is defined by the control panel window.
            var window = app.MainWindow;
            if (window is not null && TryFind(window.Resources, key!, out var windowBrush) && windowBrush is not null)
            {
                return windowBrush;
            }

            if (parameter is string fallbackKey)
            {
                if (TryFind(app.Resources, fallbackKey, out var fallback) && fallback is not null)
                {
                    return fallback;
                }

                if (window is not null &&
                    TryFind(window.Resources, fallbackKey, out var windowFallback) &&
                    windowFallback is not null)
                {
                    return windowFallback;
                }
            }
        }

        return Brushes.Transparent;
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;

    private static bool TryFind(ResourceDictionary dictionary, string key, out object? value)
    {
        if (dictionary.Contains(key))
        {
            value = dictionary[key];
            return true;
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (TryFind(merged, key, out value))
            {
                return true;
            }
        }

        value = null;
        return false;
    }
}

/// <summary>The name of a <see cref="PuppyCharacter"/>, e.g. 马尔济斯.</summary>
public sealed class CharacterNameConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is PuppyCharacter character ? PuppyCharacterInfo.Label(character) : string.Empty;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}

/// <summary>Maps <c>true</c> to a green (running) or grey (stopped) dot.</summary>
public sealed class RunStateBrushConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value is true ? "PuppyStatusOnBrush" : "PuppyStatusOffBrush";
        return new BrushKeyConverter().Convert(key, typeof(Brush), null, culture);
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}

/// <summary>Straight <see cref="bool"/> to <see cref="Visibility"/> conversion.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = value is true;
        if (parameter is string text && string.Equals(text, "invert", StringComparison.OrdinalIgnoreCase))
        {
            visible = !visible;
        }

        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Visibility.Visible;
}

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// Minimal <see cref="INotifyPropertyChanged"/> base class.
/// </summary>
/// <remarks>
/// The control panel is MVVM, so every view model needs the same three lines
/// of plumbing. A tiny hand written base class keeps the app free of an extra
/// MVVM toolkit dependency (the project only references MaterialDesignThemes
/// on purpose, see <c>LinePuppyDuo.App.csproj</c>).
/// </remarks>
public abstract class ObservableObject : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raises <see cref="PropertyChanged"/> for <paramref name="propertyName"/>.</summary>
    /// <param name="propertyName">The name of the changed property.</param>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    /// <summary>
    /// Replaces a backing field and raises <see cref="PropertyChanged"/> when
    /// the value actually differs.
    /// </summary>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="field">The backing field, by reference.</param>
    /// <param name="value">The new value.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <returns><see langword="true"/> when the value changed.</returns>
    protected bool SetProperty<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>Raises <see cref="PropertyChanged"/> for several property names at once.</summary>
    /// <param name="propertyNames">The names of the changed properties.</param>
    protected void OnPropertiesChanged(params string[] propertyNames)
    {
        foreach (var name in propertyNames)
        {
            OnPropertyChanged(name);
        }
    }
}

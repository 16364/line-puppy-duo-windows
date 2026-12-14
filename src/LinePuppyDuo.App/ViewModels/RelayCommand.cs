using System.Windows.Input;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// The command the panel binds every button to.
/// </summary>
/// <remarks>
/// <para>
/// A plain <see cref="ICommand"/> implementation: the panel is pure MVVM, so
/// <c>MainWindow.xaml.cs</c> contains no click handlers at all.
/// </para>
/// <para>
/// <see cref="RaiseCanExecuteChanged"/> is a no-op: WPF re-queries
/// <see cref="CanExecute"/> whenever the input queue goes idle, which is
/// enough for a desktop panel whose commands only change state on the UI
/// thread. (Commands that need an immediate refresh call it after a state
/// change; there is nothing hooked to it, so it stays cheap.)
/// </para>
/// </remarks>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    /// <summary>Creates a command without a parameter.</summary>
    /// <param name="execute">The action to run.</param>
    /// <param name="canExecute">Optional predicate that enables the command.</param>
    public RelayCommand(Action execute, Func<bool>? canExecute = null)
        : this(
            _ => execute(),
            canExecute is null ? null : _ => canExecute())
    {
    }

    /// <summary>Creates a command whose parameter is passed through.</summary>
    /// <param name="execute">The action to run; it receives <c>CommandParameter</c>.</param>
    /// <param name="canExecute">Optional predicate that enables the command.</param>
    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    /// <summary>
    /// Raised when the command may have become executable (or not).
    /// </summary>
    /// <remarks>
    /// This used to be an empty event. WPF re-queries <see cref="CanExecute"/>
    /// when the input queue goes idle, which is often enough for a panel
    /// whose buttons only change state on the UI thread - but it left the
    /// buttons showing a stale state until the next idle moment, and the
    /// panel's run buttons were the ones that mattered: a start button that
    /// still believed the pet was running did nothing at all when it was
    /// clicked. The event is real now, and the view model raises it the
    /// moment the pet's state changes.
    /// </remarks>
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Tells the bound controls to ask <see cref="CanExecute"/> again.
    /// </summary>
    public void RaiseCanExecuteChanged() =>
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    /// <inheritdoc />
    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            _execute(parameter);
        }
    }
}

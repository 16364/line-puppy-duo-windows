using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using LinePuppyDuo.App.ViewModels;

namespace LinePuppyDuo.App;

/// <summary>
/// The control panel. A thin view over <see cref="MainViewModel"/>: it has no
/// command logic of its own, only the view-only glue that a pure XAML window
/// cannot express (keyboard shortcuts, opening the source URL in a browser).
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    /// <summary>Creates the panel for the application wide store and pet.</summary>
    public MainWindow()
        : this(new MainViewModel())
    {
    }

    /// <summary>Creates the panel for a specific view model (used by smoke runs).</summary>
    /// <param name="viewModel">The view model.</param>
    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));

        InitializeComponent();
        DataContext = _viewModel;
        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    /// <summary>The view model behind the panel (exposed for the smoke run).</summary>
    public MainViewModel ViewModel => _viewModel;

    /// <summary>
    /// Tells the panel that the overlay was started from outside (the
    /// <c>--pet</c> command line switch), so the status row is correct.
    /// </summary>
    public void RefreshRunState()
    {
        _viewModel.RefreshFromPet();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RefreshRunState();
        Keyboard.Focus(this);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        // The pet keeps running: it is owned by the application, exactly like
        // the Android foreground service. Only the panel's subscriptions go.
        _viewModel.Detach();
    }

    /// <summary>
    /// Keyboard shortcuts that are pure navigation, not commands:
    /// <c>Ctrl+1..3</c> selects a tab, <c>Esc</c> dismisses the toast.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.D1 or Key.NumPad1:
                    _viewModel.SelectTab(0);
                    e.Handled = true;
                    return;
                case Key.D2 or Key.NumPad2:
                    _viewModel.SelectTab(1);
                    e.Handled = true;
                    return;
                case Key.D3 or Key.NumPad3:
                    _viewModel.SelectTab(2);
                    e.Handled = true;
                    return;
            }

            return;
        }

        if (e.Key == Key.Escape && _viewModel.HasNotice)
        {
            _viewModel.DismissNotice();
            e.Handled = true;
        }
    }

    /// <summary>Opens the source repository of the Android original.</summary>
    private void OnOpenSourceClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(AboutTabViewModel.SourceUrl)
            {
                UseShellExecute = true,
            });
        }
        catch (Exception exception)
        {
            _viewModel.Report(NoticeKind.Warning, $"打不开浏览器：{exception.Message}");
        }
    }
}

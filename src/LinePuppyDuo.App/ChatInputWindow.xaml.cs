using System;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.App;

/// <summary>
/// The chat input window.
/// </summary>
/// <remarks>
/// <para>The Android original is a full-screen overlay window with a card
/// anchored to the bottom, because a phone's soft keyboard covers the lower
/// half of the screen. A desktop has no such problem, so this is a plain
/// dialog - which is also what the user expects on Windows.</para>
/// <para>The window owns no chat logic: it forwards the text to
/// <see cref="ChatService"/> and shows whatever status it reports.</para>
/// </remarks>
public partial class ChatInputWindow : Window
{
    private readonly ChatService _chat;
    private readonly Action<PuppyCharacter>? _characterChanged;
    private CancellationTokenSource? _requestCts;
    private PuppyCharacter _character = PuppyCharacter.Maltese;

    /// <summary>
    /// True once the window started closing.
    /// </summary>
    /// <remarks>
    /// The stream finishes on a background thread and posts its last status
    /// update to the dispatcher; by then the window may already be gone, and
    /// touching its elements would throw.
    /// </remarks>
    private bool _isClosing;

    public ChatInputWindow(
        ChatService chat,
        PuppyCharacter initialCharacter,
        Action<PuppyCharacter>? characterChanged = null)
    {
        InitializeComponent();

        _chat = chat ?? throw new ArgumentNullException(nameof(chat));
        _characterChanged = characterChanged;

        _character = initialCharacter;
        UpdateCharacterButtons();

        InputBox.Focus();
    }

    /// <summary>Raised when the window closes; the caller cancels the request.</summary>
    public event Action? ClosedByUser;

    private void OnCharacterClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button)
        {
            return;
        }

        _character = (button.Tag as string) == "Golden"
            ? PuppyCharacter.GoldenRetriever
            : PuppyCharacter.Maltese;

        UpdateCharacterButtons();
        _characterChanged?.Invoke(_character);
    }

    private void UpdateCharacterButtons()
    {
        var maltese = _character == PuppyCharacter.Maltese;
        MalteseButton.FontWeight = maltese ? FontWeights.Bold : FontWeights.Normal;
        GoldenButton.FontWeight = maltese ? FontWeights.Normal : FontWeights.Bold;
        CharacterHint.Text = $"当前对话：{PuppyCharacterInfo.Label(_character)} · {PuppyCharacterInfo.Tagline(_character)}";
    }

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            e.Handled = true;
            OnSendClick(this, new RoutedEventArgs());
        }
    }

    private async void OnSendClick(object sender, RoutedEventArgs e)
    {
        var text = InputBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        InputBox.Clear();
        SetBusy(true);
        StatusText.Text = "正在思考…";

        try
        {
            // A fresh token per request; cancelling it really aborts the HTTP
            // request, so the server stops generating (and stops charging).
            //
            // Cancelling runs every registered callback synchronously, and a
            // callback that fails makes Cancel() throw. That has to happen
            // inside the try: an exception in front of it would skip the
            // finally and leave the input box and the send button disabled
            // for good.
            CancelRequest();
            _requestCts = new CancellationTokenSource();

            await _chat.SendAsync(text, _character, SetStatus, _requestCts.Token);
        }
        catch (Exception exception)
        {
            // An async void handler must never let an exception escape: it
            // would end up in the dispatcher and show a crash dialog. Closing
            // the window while a request is running is a normal thing to do.
            LogCrash(exception);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// Cancels the running request, if any.
    /// </summary>
    /// <remarks>
    /// <see cref="CancellationTokenSource.Cancel"/> runs the registered
    /// callbacks synchronously and wraps a failing one into an
    /// <see cref="AggregateException"/>. Cancelling must never throw: this is
    /// called from event handlers, where an exception would end up as a crash
    /// dialog and would skip the cleanup that follows.
    /// </remarks>
    private void CancelRequest()
    {
        var cts = _requestCts;
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (Exception exception)
        {
            LogCrash(exception);
        }
    }

    /// <summary>
    /// Writes an exception to the crash log.
    /// </summary>
    /// <remarks>
    /// The same file the application-level handler uses, so a failure in the
    /// chat window does not get lost.
    /// </remarks>
    private static void LogCrash(Exception exception)
    {
        try
        {
            var path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "line-puppy-duo",
                "crash.log");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.AppendAllText(
                path,
                $"[{DateTime.Now:HH:mm:ss}] chat window: {exception}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never mask the original failure.
        }
    }

    private void SetStatus(string message)
    {
        // The stream completes on a background thread. BeginInvoke (rather than
        // the blocking Invoke) keeps that thread free, and it does not throw
        // when the window is closing - which is exactly when the last status
        // update arrives.
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_isClosing)
            {
                return;
            }

            StatusText.Text = message;
            StatusText.Foreground = message.Contains("失败") || message.Contains("超时") || message.Contains("没锁门")
                ? (System.Windows.Media.Brush)FindResource("PanelPrimary")
                : (System.Windows.Media.Brush)FindResource("PanelMuted");
        }));
    }

    private void SetBusy(bool busy)
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_isClosing)
            {
                return;
            }

            SendButton.IsEnabled = !busy;
            InputBox.IsEnabled = !busy;
            CancelButton.Content = busy ? "停止" : "取消";
        }));
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (_requestCts is not null && !_requestCts.IsCancellationRequested && SendButton.IsEnabled == false)
        {
            // A request is running: stop it instead of closing.
            CancelRequest();
            return;
        }

        Close();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosing = true;

        try
        {
            // Closing the window must abort a running request: the Android
            // v1.5.3 changelog calls this out as a bug fix - "cancel" used to stop
            // only the UI while the server kept generating.
            CancelRequest();
            _requestCts?.Dispose();
            _requestCts = null;
        }
        finally
        {
            // The owner has to learn that the window is gone - otherwise it
            // would keep a reference to a closed window and every later
            // double click on the pet would fail.
            ClosedByUser?.Invoke();
            base.OnClosed(e);
        }
    }
}

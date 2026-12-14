using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using LinePuppyDuo.Platform.Diagnostics;

namespace LinePuppyDuo.Platform.Windows;

/// <summary>
/// Pointer position in window-local physical pixels.
/// </summary>
public readonly struct PointerEventArgs
{
    public PointerEventArgs(int x, int y)
    {
        X = x;
        Y = y;
    }

    public int X { get; }

    public int Y { get; }
}

/// <summary>
/// A topmost, click-through, per-pixel transparent overlay window.
///
/// This is the Windows counterpart of Android's
/// <c>TYPE_APPLICATION_OVERLAY</c> window plus <c>FLAG_NOT_FOCUSABLE</c>.
///
/// Why a raw Win32 layered window instead of a WPF window with
/// <c>AllowsTransparency="True"</c>:
/// <list type="bullet">
///   <item>
///     A layered window built with <c>UpdateLayeredWindow</c> lets the mouse
///     messages fall through the pixels whose alpha is zero - the transparent
///     margin around the sprite must not swallow clicks meant for the
///     application underneath. A WPF transparent window does not do that.
///   </item>
///   <item>
///     The window must never take focus away from the user's application.
///     <c>WS_EX_NOACTIVATE</c> guarantees that.
///   </item>
///   <item>
///     The overlay has to keep animating at 60fps even while the WPF UI thread
///     is busy, so it lives on its own thread with its own message loop.
///   </item>
/// </list>
/// </summary>
public sealed class OverlayWindow : IDisposable
{
    private const string WindowClassName = "LinePuppyDuoOverlayWindow";

    /// <summary>Milliseconds between timer ticks. The frame callback decides
    /// how many ticks make up one rendered frame.</summary>
    /// <remarks>
    /// The timer used to fire every millisecond and the frame callback drew
    /// every sixth tick. That meant a thousand wake-ups per second on every
    /// overlay thread - and there are three of them - just to produce sixty
    /// frames. The wake-ups are not free: the threads ran at an elevated
    /// priority, so they took the CPU away from the WPF UI thread, and the
    /// control panel stopped answering.
    /// </remarks>
    private const int TimerPeriodMs = 16;

    /// <summary>
    /// How many timer ticks make up one rendered frame.
    /// </summary>
    /// <remarks>
    /// One tick per frame: the timer already runs at the frame rate, so the
    /// counter would only add work. Sixty frames per second is what the
    /// Android original gets from <c>Choreographer</c> and what the eye needs
    /// anyway.
    /// </remarks>
    private const int FrameIntervalTicks = 1;

    private static readonly object ClassLock = new();
    private static bool _classRegistered;
    private static readonly IntPtr Null = IntPtr.Zero;

    // Rooted for the process lifetime: the window procedure is a delegate and
    // the CLR must never collect it while Win32 still owns the pointer.
    private static readonly NativeWindowProc WindowProcedure = OnWindowMessage;

    private static readonly ConcurrentDictionary<IntPtr, OverlayWindow> Instances = new();

    private readonly ConcurrentQueue<Action> _commands = new();
    private readonly ManualResetEventSlim _started = new(false);
    private readonly string _title;

    private Thread? _thread;
    private IntPtr _window;
    private IntPtr _screenDc;
    private IntPtr _memoryDc;
    private IntPtr _dibBitmap;
    private IntPtr _previousBitmap;
    private IntPtr _dibBits;
    private IntPtr _timer;
    private int _pixelWidth;
    private int _pixelHeight;
    private int _stride;
    private int _windowX;
    private int _windowY;
    private volatile bool _running;

    /// <summary>
    /// True once the render thread has left its loop.
    /// </summary>
    /// <remarks>
    /// The loop can end without anybody asking it to: a failed wait, an
    /// exception in the frame callback that escaped the guard, or the window
    /// being destroyed from the outside. The owner has to be able to tell
    /// that apart from "still running".
    /// </remarks>
    private volatile bool _renderThreadExited;

    /// <summary>True while the thread is running and has not been disposed.</summary>
    private bool _disposed;

    private Action<IntPtr, int>? _onFrame;
    private Exception? _startupError;
    private bool _presentErrorLogged;

    /// <summary>
    /// The opacity of the whole window, applied through
    /// <c>UpdateLayeredWindow</c>'s <c>SourceConstantAlpha</c>.
    /// </summary>
    /// <remarks>
    /// Written by the UI thread and read by the render thread, so it has to
    /// be volatile: the opacity slider has to take effect on the very next
    /// frame instead of waiting for a command to be queued.
    /// </remarks>
    private volatile byte _constantAlpha = 255;

    /// <summary>
    /// True once a frame has really been presented to the compositor.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A layered window that is shown before its first
    /// <c>UpdateLayeredWindow</c> paints an undefined surface over the
    /// desktop - on this machine plainly black. The very first frames are
    /// also the slowest ones (a sprite sheet has to be decoded), so that
    /// window would sit there as a black rectangle for a good part of a
    /// second.
    /// </para>
    /// <para>
    /// The window therefore stays hidden until there is something to show.
    /// </para>
    /// </remarks>
    private bool _presented;

    /// <summary>
    /// True while the window wants to be on screen but has nothing to show
    /// yet.
    /// </summary>
    private bool _showPending;
    private int _renderThreadId;
    private int _frameIntervalTicks = FrameIntervalTicks;
    private long _tickCounter;

    /// <summary>
    /// True while the window is on screen. Written on the render thread, so it
    /// may only be read from there.
    /// </summary>
    private bool _isVisible;

    /// <summary>
    /// True while the frame callback is running.
    /// </summary>
    /// <remarks>
    /// The callback writes into the pixel buffer it was handed, so that buffer
    /// has to stay alive for the whole callback. A resize frees the old buffer,
    /// so a resize that arrives while a frame is being drawn is deferred until
    /// the frame is over - see <see cref="ResizeNow"/>.
    /// </remarks>
    private bool _inFrame;

    /// <summary>
    /// A resize that was requested while a frame callback was running.
    /// </summary>
    private int _pendingResizeWidth;

    /// <summary>A resize that was requested while a frame callback was running.</summary>
    private int _pendingResizeHeight;

    /// <summary>True when a deferred resize is waiting to be applied.</summary>
    private bool _resizePending;

    public OverlayWindow(string title, int pixelWidth, int pixelHeight)
    {
        _title = title;
        _pixelWidth = Math.Max(1, pixelWidth);
        _pixelHeight = Math.Max(1, pixelHeight);
        _stride = _pixelWidth * 4;
    }

    /// <summary>The native window handle. Valid after <see cref="Start"/> returns.</summary>
    public IntPtr Handle => _window;

    /// <summary>
    /// True while the window is on screen.
    /// </summary>
    /// <remarks>
    /// The flag is written on the render thread (that is where
    /// <see cref="SetVisible"/> runs), so it may only be read from there.
    /// </remarks>
    public bool IsVisible => _isVisible;

    /// <summary>
    /// True while the render thread is alive and the native window exists.
    /// </summary>
    /// <remarks>
    /// An overlay can die without the application noticing it: the render
    /// thread ends and the native window is destroyed with it, while the
    /// managed side still holds a handle that points nowhere. A pet that is
    /// "running" in that state is invisible on the screen, and a start
    /// request that only looks at the handle would do nothing - which is
    /// exactly how the panel's start button could be turned into a dead end.
    /// </remarks>
    public bool IsAlive
    {
        get
        {
            if (_disposed)
            {
                // A disposed overlay is gone, even while its render thread
                // is still winding down in the background. Answering "yes"
                // here would keep the pet from being rebuilt.
                return false;
            }

            if (_renderThreadExited)
            {
                return false;
            }

            var window = Volatile.Read(ref _window);
            return window != Null && NativeMethods.IsWindow(window);
        }
    }

    public int PixelWidth => _pixelWidth;

    public int PixelHeight => _pixelHeight;

    /// <summary>Raised on the render thread when the left button goes down.</summary>
    public event Action<PointerEventArgs>? PointerPressed;

    /// <summary>Raised on the render thread when the mouse moves.</summary>
    public event Action<PointerEventArgs>? PointerMoved;

    /// <summary>Raised on the render thread when the left button goes up.</summary>
    public event Action<PointerEventArgs>? PointerReleased;

    /// <summary>Raised on the render thread on a double click.</summary>
    public event Action? DoubleClicked;

    /// <summary>Raised on the render thread on a right click.</summary>
    public event Action? ContextRequested;

    /// <summary>
    /// Starts the render thread, creates the window and enters the message
    /// loop. <paramref name="onFrame"/> is invoked on the render thread with
    /// the address of the BGRA premultiplied pixel buffer and its stride; the
    /// buffer is presented to the screen right after the callback returns.
    /// </summary>
    public void Start(Action<IntPtr, int> onFrame)
    {
        if (_thread is not null)
        {
            throw new InvalidOperationException("The overlay has already been started.");
        }

        _onFrame = onFrame;
        _running = true;
        _thread = new Thread(RenderLoop)
        {
            IsBackground = true,
            Name = "LinePuppyDuo Overlay",

            // Normal, not AboveNormal: the WPF UI thread shares the machine
            // with three overlay threads, and the panel has to stay responsive
            // even while the pet animates.
            Priority = ThreadPriority.Normal,
        };
        _thread.Start();

        // The wait needs a timeout: a render thread that never reaches its
        // first frame would freeze the caller - the WPF UI thread - for
        // good, and the application would stop answering altogether.
        if (!_started.Wait(TimeSpan.FromSeconds(5)))
        {
            throw new InvalidOperationException(
                "The overlay window did not start within five seconds.");
        }

        // The render loop swallows its own exceptions so a crashing frame
        // cannot take the process down, but a failure during start-up has to
        // reach the caller - otherwise the overlay silently never appears.
        if (_startupError is not null)
        {
            throw new InvalidOperationException("The overlay window could not be created.", _startupError);
        }
    }

    /// <summary>Queues work that runs on the render thread.</summary>
    /// <remarks>
    /// Nothing is queued after the window has been disposed: the render thread
    /// is gone and the queue would only grow.
    /// </remarks>
    public void Post(Action action)
    {
        if (!_running)
        {
            return;
        }

        _commands.Enqueue(action);
    }

    /// <summary>Moves the window, in physical screen pixels.</summary>
    public void MoveTo(int x, int y) => Post(() => SetPosition(x, y));

    /// <summary>
    /// The current position of the window on the virtual desktop, in physical
    /// pixels.
    /// </summary>
    public (int X, int Y) Position
    {
        get
        {
            // GetWindowRect is a plain query into the window manager, so it
            // can be answered from any thread. Asking the render thread
            // instead would hand back the position of the last queued
            // command - which is usually (0,0) by the time the caller reads
            // it, and would put the pet in the top left corner of the
            // desktop.
            var window = Volatile.Read(ref _window);
            if (window != Null && NativeMethods.GetWindowRect(window, out var rect))
            {
                return (rect.Left, rect.Top);
            }

            return (0, 0);
        }
    }

    /// <summary>
    /// Captures the mouse so that the window keeps receiving the move and
    /// release messages after the cursor leaves it.
    /// </summary>
    /// <remarks>
    /// This is what makes dragging the pet possible: without the capture the
    /// pet would stop following the cursor as soon as it moved faster than
    /// the window.
    /// </remarks>
    public void CapturePointer()
    {
        // The capture has to be taken *now*: when the call comes from the
        // render thread (which is the case for a mouse-down handler) an
        // asynchronous post would let the cursor move away before the capture
        // was in place, and the drag would never start.
        if (Environment.CurrentManagedThreadId == _renderThreadId)
        {
            NativeMethods.SetCapture(_window);
            return;
        }

        Post(() => NativeMethods.SetCapture(_window));
    }

    /// <summary>Releases the mouse capture.</summary>
    public void ReleasePointer()
    {
        if (Environment.CurrentManagedThreadId == _renderThreadId)
        {
            NativeMethods.ReleaseCapture();
            return;
        }

        Post(() => NativeMethods.ReleaseCapture());
    }

    /// <summary>
    /// The cursor position on the virtual desktop, in physical pixels.
    /// </summary>
    public static (int X, int Y) CursorPosition()
    {
        if (NativeMethods.GetCursorPos(out var point))
        {
            return (point.X, point.Y);
        }

        return (0, 0);
    }

    /// <summary>Shows or hides the window without stealing focus.</summary>
    public void SetVisible(bool visible) =>
        Post(() =>
        {
            _isVisible = visible;

            if (!visible)
            {
                NativeMethods.ShowWindow(_window, NativeMethods.SW_HIDE);
                _showPending = false;
                return;
            }

            // A layered window that is shown before its first
            // UpdateLayeredWindow paints an undefined - black - surface over
            // the desktop. The window therefore waits for the first frame
            // that has really been presented.
            if (!_presented)
            {
                _showPending = true;
                return;
            }

            NativeMethods.ShowWindow(_window, NativeMethods.SW_SHOWNOACTIVATE);
        });

    /// <summary>
    /// Sets the opacity of the whole window, 0..255.
    /// </summary>
    /// <remarks>
    /// Applied through <c>UpdateLayeredWindow</c>'s <c>SourceConstantAlpha</c>,
    /// which multiplies every pixel's own alpha. This is the Windows
    /// counterpart of Android's <c>LayoutParams.alpha</c> on the overlay
    /// window.
    /// </remarks>
    public void SetAlpha(byte alpha) => _constantAlpha = alpha;

    /// <summary>
    /// Resizes the window. The pixel buffer is recreated, so it may only be
    /// called from the render thread (use <see cref="Post"/> otherwise).
    /// </summary>
    public void Resize(int pixelWidth, int pixelHeight) => Post(() => ResizeCore(pixelWidth, pixelHeight));

    /// <summary>
    /// Resizes the window immediately, on the calling thread.
    /// </summary>
    /// <remarks>
    /// <b>Render thread only.</b> Use this when the caller is already on the
    /// render thread and needs the new size to be effective immediately - for
    /// example right before a frame is copied into the pixel buffer. The
    /// asynchronous <see cref="Resize"/> would leave the old buffer in place
    /// for one more frame, and a copy sized for the new window would then run
    /// past the end of the old buffer.
    /// <para>
    /// A resize that arrives <em>while a frame is being drawn</em> is deferred
    /// to the end of the frame. The frame callback is writing into the pixel
    /// buffer at that moment; freeing it under the callback's feet would leave
    /// the callback with a dangling pointer, and the copy that follows would
    /// write into freed memory. That corrupts the GDI heap and the CLR
    /// reports it as an internal error (0x80131506) - the "闪退" that used to
    /// happen whenever the size slider was dragged.
    /// </para>
    /// </remarks>
    public void ResizeNow(int pixelWidth, int pixelHeight)
    {
        if (Environment.CurrentManagedThreadId != _renderThreadId)
        {
            Resize(pixelWidth, pixelHeight);
            return;
        }

        if (_inFrame)
        {
            _pendingResizeWidth = Math.Max(1, pixelWidth);
            _pendingResizeHeight = Math.Max(1, pixelHeight);
            _resizePending = true;
            return;
        }

        ResizeCore(pixelWidth, pixelHeight);
    }

    /// <summary>Windows scale factor (1.0 = 100%) for the monitor the window is on.</summary>
    public double DpiScale
    {
        get
        {
            var dpi = NativeMethods.GetDpiForWindow(_window);
            return dpi == 0 ? 1.0 : dpi / 96.0;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_renderThreadExited)
        {
            // The render thread is already gone and has released the native
            // resources itself. There is nothing to stop any more, and the
            // start event is left alone: the thread may still be inside its
            // own finally block, and disposing it now would make that block
            // throw on a background thread.
            _thread = null;
            return;
        }

        _running = false;

        // The window goes away at once: the render thread destroys it when
        // its loop ends, and that can take a frame or two. Until then the pet
        // would still be on the screen although the user just put it away.
        var window = Volatile.Read(ref _window);
        if (window != Null)
        {
            NativeMethods.ShowWindow(window, NativeMethods.SW_HIDE);

            // Wake the message loop up.
            NativeMethods.PostMessage(window, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }

        var thread = Volatile.Read(ref _thread);
        if (thread is null || !thread.IsAlive)
        {
            Volatile.Write(ref _thread, null);
            return;
        }

        // The render thread must not be waited for on the calling thread: the
        // caller is usually the WPF UI thread, and three overlays times a one
        // second timeout is long enough for Windows to declare the whole
        // application hung - which is exactly what "the app stops responding"
        // looks like when the pet is stopped or restarted.
        //
        // The render thread releases the native resources itself when its
        // loop ends, so all that is left here is to let it finish in the
        // background. The start event is left alone as well: the thread may
        // still be inside its own finally block, and disposing the event now
        // would make that block throw on a background thread.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                if (thread.Join(TimeSpan.FromSeconds(5)))
                {
                    Volatile.Write(ref _thread, null);
                }
                else
                {
                    Diagnostics.OverlayLog.Write(
                        "overlay: the render thread did not stop within the timeout");
                }
            }
            catch (Exception exception)
            {
                Diagnostics.OverlayLog.Write(
                    "overlay: the render thread could not be joined", exception);
            }
        });
    }

    /// <summary>
    /// Waits for the render thread to end.
    /// </summary>
    /// <remarks>
    /// The normal stop path does not wait: the render thread releases the
    /// native resources itself. This is for the owner of those resources -
    /// the Skia objects the frame callback draws with must not be released
    /// while the thread is still drawing with them.
    /// </remarks>
    /// <param name="timeout">How long to wait at most.</param>
    /// <returns>True when the thread has ended.</returns>
    public bool WaitForExit(TimeSpan timeout)
    {
        var thread = Volatile.Read(ref _thread);
        if (thread is null || !thread.IsAlive)
        {
            return true;
        }

        return thread.Join(timeout);
    }

    // ---- Render thread ---------------------------------------------------

    private void RenderLoop()
    {
        try
        {
            _renderThreadId = Environment.CurrentManagedThreadId;
            EnsureWindowClassRegistered();

            var module = NativeMethods.GetModuleHandle(null);
            _window = NativeMethods.CreateWindowEx(
                NativeMethods.WS_EX_LAYERED
                | NativeMethods.WS_EX_TOOLWINDOW
                | NativeMethods.WS_EX_NOACTIVATE
                | NativeMethods.WS_EX_TOPMOST,
                WindowClassName,
                _title,
                NativeMethods.WS_POPUP,
                0,
                0,
                _pixelWidth,
                _pixelHeight,
                Null,
                Null,
                module,
                Null);

            if (_window == Null)
            {
                throw new InvalidOperationException(
                    $"CreateWindowEx failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            Instances[_window] = this;
            OverlayLog.Write($"window created: 0x{_window.ToInt64():X}, size {_pixelWidth}x{_pixelHeight}");

            _screenDc = NativeMethods.GetDC(Null);
            _memoryDc = NativeMethods.CreateCompatibleDC(_screenDc);
            CreatePixelBuffer(_pixelWidth, _pixelHeight);

            _timer = NativeMethods.CreateWaitableTimerEx(
                Null,
                null,
                NativeMethods.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,
                NativeMethods.TIMER_ALL_ACCESS);

            if (_timer == Null)
            {
                // Older Windows: fall back to the default timer resolution.
                _timer = NativeMethods.CreateWaitableTimerEx(
                    Null, null, 0, NativeMethods.TIMER_ALL_ACCESS);
            }

            if (_timer == Null)
            {
                OverlayLog.Write("waitable timer unavailable, falling back to a 1 ms sleep loop");
            }
            else
            {
                var due = -10000L; // relative, 100ns units -> 1 ms
                if (!NativeMethods.SetWaitableTimer(_timer, ref due, TimerPeriodMs, Null, Null, false))
                {
                    OverlayLog.Write($"SetWaitableTimer failed: {Marshal.GetLastWin32Error()}");
                }
            }

            _started.Set();

            if (_timer == Null)
            {
                RunFallbackLoop();
                return;
            }

            var handles = new[] { _timer };
            while (true)
            {
                DrainMessages();
                DrainCommands();

                if (!_running)
                {
                    break;
                }

                var result = NativeMethods.MsgWaitForMultipleObjects(
                    1,
                    handles,
                    false,
                    NativeMethods.INFINITE,
                    NativeMethods.QS_ALLINPUT);

                if (result == NativeMethods.WAIT_OBJECT_0)
                {
                    OnTimerTick();
                }
                else if (result == NativeMethods.WAIT_FAILED)
                {
                    OverlayLog.Write($"MsgWaitForMultipleObjects failed: {Marshal.GetLastWin32Error()}");
                    break;
                }
            }

            // Drain once more. The owners post their cleanup commands (which
            // release the Skia bitmaps) right before disposing the window; if
            // the loop broke out without running the queue, those commands
            // would never run and every native bitmap would leak. The radial
            // menu alone holds a full-screen bitmap - about 32 MB.
            DrainCommands();
        }
        catch (Exception exception)
        {
            _startupError = exception;
            OverlayLog.Write("render loop failed", exception);
            System.Diagnostics.Debug.WriteLine($"Overlay render loop failed: {exception}");
        }
        finally
        {
            CleanupNativeResources();
            _renderThreadExited = true;

            try
            {
                _started.Set();
            }
            catch (ObjectDisposedException)
            {
                // The owner disposed the start event while this thread was
                // finishing. Throwing here would take the whole process down
                // over a handle that is already gone.
            }
        }
    }

    /// <summary>
    /// Fallback frame pump for systems where a high-resolution waitable timer
    /// cannot be created. Slightly less precise, but it keeps the overlay
    /// alive.
    /// </summary>
    private void RunFallbackLoop()
    {
        while (true)
        {
            DrainMessages();
            DrainCommands();

            if (!_running)
            {
                break;
            }

            OnTimerTick();
            Thread.Sleep(1);
        }

        DrainCommands();
    }

    private void OnTimerTick()
    {
        _tickCounter++;
        if (_tickCounter < _frameIntervalTicks)
        {
            return;
        }

        _tickCounter = 0;

        try
        {
            // The frame callback is only called with a live pixel buffer. If the
            // buffer could not be created there is nothing to draw into, and
            // handing a null pointer to the callback would turn a failed
            // allocation into an access violation.
            if (_dibBits != Null)
            {
                _inFrame = true;
                try
                {
                    _onFrame?.Invoke(_dibBits, _stride);
                }
                finally
                {
                    _inFrame = false;
                }
            }

            // A resize that was requested during the frame is applied now, when
            // it can no longer invalidate the buffer the callback was using.
            ApplyPendingResize();

            Present();
        }
        catch (Exception exception)
        {
            OverlayLog.Write("frame failed", exception);
            System.Diagnostics.Debug.WriteLine($"Overlay frame failed: {exception}");
        }
    }

    /// <summary>
    /// Applies a resize that was deferred because a frame was being drawn.
    /// </summary>
    private void ApplyPendingResize()
    {
        if (!_resizePending)
        {
            return;
        }

        _resizePending = false;

        var width = _pendingResizeWidth;
        var height = _pendingResizeHeight;
        _pendingResizeWidth = 0;
        _pendingResizeHeight = 0;

        ResizeCore(width, height);
    }

    private void Present()
    {
        if (_window == Null || _dibBits == Null)
        {
            return;
        }

        // A hidden window must not be presented. UpdateLayeredWindow uploads
        // the whole pixel buffer to the desktop compositor, and the radial
        // menu's buffer is the size of the whole screen: doing that sixty
        // times a second for a window nobody can see kept the compositor busy,
        // and the whole desktop - including this application's own panel -
        // stopped keeping up.
        if (!_isVisible)
        {
            return;
        }

        // NOTE: for UpdateLayeredWindow the destination point is the position
        // of the layered window on the screen - not a draw offset. Passing
        // (0,0) would drag the pet back to the top-left corner on every
        // frame, so the current position has to be tracked here.
        var destination = new NativeMethods.POINT(_windowX, _windowY);
        var size = new NativeMethods.SIZE(_pixelWidth, _pixelHeight);
        var source = new NativeMethods.POINT(0, 0);
        var blend = new NativeMethods.BLENDFUNCTION
        {
            BlendOp = NativeMethods.AC_SRC_OVER,
            BlendFlags = 0,
            SourceConstantAlpha = _constantAlpha,
            AlphaFormat = NativeMethods.AC_SRC_ALPHA,
        };

        if (!NativeMethods.UpdateLayeredWindow(
                _window,
                Null,
                ref destination,
                ref size,
                _memoryDc,
                ref source,
                0,
                ref blend,
                NativeMethods.ULW_ALPHA))
        {
            if (!_presentErrorLogged)
            {
                _presentErrorLogged = true;
                OverlayLog.Write($"UpdateLayeredWindow failed: {Marshal.GetLastWin32Error()}");
            }

            // Nothing reached the compositor, so there is still nothing to
            // show: the window stays hidden.
            return;
        }

        // There is a picture on the screen now, so the window may be shown.
        _presented = true;

        if (_showPending && _isVisible)
        {
            _showPending = false;
            NativeMethods.ShowWindow(_window, NativeMethods.SW_SHOWNOACTIVATE);
        }
    }

    private void DrainCommands()
    {
        while (_commands.TryDequeue(out var command))
        {
            try
            {
                command();
            }
            catch (Exception exception)
            {
                OverlayLog.Write("command failed", exception);
                System.Diagnostics.Debug.WriteLine($"Overlay command failed: {exception}");
            }
        }
    }

    private void DrainMessages()
    {
        while (NativeMethods.PeekMessage(out var message, Null, 0, 0, NativeMethods.PM_REMOVE))
        {
            if (message.message == NativeMethods.WM_QUIT)
            {
                _running = false;
                break;
            }

            NativeMethods.TranslateMessage(ref message);
            NativeMethods.DispatchMessage(ref message);
        }
    }

    private void SetPosition(int x, int y)
    {
        _windowX = x;
        _windowY = y;
        NativeMethods.SetWindowPos(
            _window,
            new IntPtr(-1), // HWND_TOPMOST
            x,
            y,
            0,
            0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER);
    }

    private void ResizeCore(int pixelWidth, int pixelHeight)
    {
        pixelWidth = Math.Max(1, pixelWidth);
        pixelHeight = Math.Max(1, pixelHeight);
        if (pixelWidth == _pixelWidth && pixelHeight == _pixelHeight)
        {
            return;
        }

        // The new buffer is built *before* the old one is released. If the
        // allocation fails (a huge bubble, a machine that is out of memory)
        // the window keeps the buffer it already has: releasing first would
        // leave the window without any pixel buffer, and the next frame would
        // copy the picture into a null pointer - an access violation that the
        // CLR reports as an internal error.
        if (!TryCreatePixelBuffer(pixelWidth, pixelHeight, out var bitmap, out var bits, out _))
        {
            OverlayLog.Write(
                $"CreateDIBSection failed for {pixelWidth}x{pixelHeight}: {Marshal.GetLastWin32Error()}");
            return;
        }

        var oldBitmap = _dibBitmap;

        _dibBitmap = bitmap;
        _dibBits = bits;
        // _previousBitmap is the object the memory DC held before the first
        // DIB was selected into it. It is what ReleasePixelBuffer must restore;
        // overwriting it with the *previous DIB* (the value SelectObject returns
        // while creating the new one) made cleanup select a deleted handle and
        // left the DC showing the wrong surface after a resize.
        _pixelWidth = pixelWidth;
        _pixelHeight = pixelHeight;
        _stride = pixelWidth * 4;

        // SelectObject already deselected the old DIB, so it is safe to free it
        // now. Do not select it (or the DC's original object) back in: the new
        // DIB has to stay selected for UpdateLayeredWindow to present it.
        if (oldBitmap != Null)
        {
            NativeMethods.DeleteObject(oldBitmap);
        }

        NativeMethods.SetWindowPos(
            _window,
            new IntPtr(-1),
            0,
            0,
            pixelWidth,
            pixelHeight,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER);

        // Between the resize and the next frame the window has a new size but
        // no new picture, and what the desktop shows in that gap is
        // undefined - a black rectangle. The window is therefore hidden for
        // that one frame and shown again as soon as the new buffer has been
        // presented.
        if (_isVisible)
        {
            NativeMethods.ShowWindow(_window, NativeMethods.SW_HIDE);
            _showPending = true;
        }
    }

    /// <summary>
    /// Creates the DIB the window draws into and selects it into the memory
    /// device context.
    /// </summary>
    /// <returns>
    /// True on success. On failure nothing was allocated and the caller keeps
    /// its current buffer.
    /// </returns>
    private bool TryCreatePixelBuffer(
        int width,
        int height,
        out IntPtr bitmap,
        out IntPtr bits,
        out IntPtr previous)
    {
        bitmap = Null;
        bits = Null;
        previous = Null;

        var info = new NativeMethods.BITMAPINFO
        {
            biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFO>(),
            biWidth = width,
            biHeight = -height, // negative height -> top-down DIB
            biPlanes = 1,
            biBitCount = 32,
            biCompression = NativeMethods.BI_RGB,
            biSizeImage = (uint)(width * height * 4),
        };

        bitmap = NativeMethods.CreateDIBSection(
            _screenDc,
            ref info,
            NativeMethods.DIB_RGB_COLORS,
            out bits,
            Null,
            0);

        if (bitmap == Null)
        {
            bits = Null;
            return false;
        }

        // A fresh DIB section holds whatever the memory pool handed out. The
        // part of the buffer that the next frame does not paint would be
        // presented as an opaque black block, so a new buffer always starts
        // out transparent.
        ClearBits(bits, width * height * 4);

        previous = NativeMethods.SelectObject(_memoryDc, bitmap);
        return true;
    }

    /// <summary>
    /// Zeroes a block of memory.
    /// </summary>
    /// <param name="bits">The address of the block.</param>
    /// <param name="byteCount">Its size, in bytes.</param>
    private static unsafe void ClearBits(IntPtr bits, int byteCount)
    {
        if (bits == Null || byteCount <= 0)
        {
            return;
        }

        new Span<byte>((void*)bits, byteCount).Clear();
    }

    private void CreatePixelBuffer(int width, int height)
    {
        if (!TryCreatePixelBuffer(width, height, out var bitmap, out var bits, out var previous))
        {
            throw new InvalidOperationException(
                $"CreateDIBSection failed with Win32 error {Marshal.GetLastWin32Error()}.");
        }

        _dibBitmap = bitmap;
        _dibBits = bits;
        _previousBitmap = previous;
        _stride = width * 4;
    }

    private void ReleasePixelBuffer()
    {
        if (_memoryDc != Null && _previousBitmap != Null)
        {
            NativeMethods.SelectObject(_memoryDc, _previousBitmap);
            _previousBitmap = Null;
        }

        if (_dibBitmap != Null)
        {
            NativeMethods.DeleteObject(_dibBitmap);
            _dibBitmap = Null;
            _dibBits = Null;
        }
    }

    private void CleanupNativeResources()
    {
        if (_timer != Null)
        {
            NativeMethods.CancelWaitableTimer(_timer);
            NativeMethods.CloseHandle(_timer);
            _timer = Null;
        }

        if (_window != Null)
        {
            Instances.TryRemove(_window, out _);
            NativeMethods.DestroyWindow(_window);
            _window = Null;
        }

        ReleasePixelBuffer();

        if (_memoryDc != Null)
        {
            NativeMethods.DeleteDC(_memoryDc);
            _memoryDc = Null;
        }

        if (_screenDc != Null)
        {
            NativeMethods.ReleaseDC(Null, _screenDc);
            _screenDc = Null;
        }
    }

    // ---- Window procedure -------------------------------------------------

    private static IntPtr OnWindowMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (!Instances.TryGetValue(hWnd, out var instance))
        {
            return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
        }

        // An exception that escapes a native window procedure terminates the
        // whole process - it does not go through the WPF exception handler.
        // Every callback below is user code, so it is wrapped here.
        try
        {
            switch (message)
            {
                case NativeMethods.WM_DESTROY:
                    NativeMethods.PostQuitMessage(0);
                    return IntPtr.Zero;

                case NativeMethods.WM_LBUTTONDOWN:
                    instance.PointerPressed?.Invoke(ToPoint(lParam));
                    return IntPtr.Zero;

                case NativeMethods.WM_LBUTTONUP:
                    instance.PointerReleased?.Invoke(ToPoint(lParam));
                    return IntPtr.Zero;

                case NativeMethods.WM_LBUTTONDBLCLK:
                    instance.DoubleClicked?.Invoke();
                    return IntPtr.Zero;

                case NativeMethods.WM_MOUSEMOVE:
                    instance.PointerMoved?.Invoke(ToPoint(lParam));
                    return IntPtr.Zero;

                case NativeMethods.WM_RBUTTONUP:
                    instance.ContextRequested?.Invoke();
                    return IntPtr.Zero;

                case NativeMethods.WM_NCHITTEST:
                    // The layered window already lets clicks through the fully
                    // transparent pixels, so the whole rectangle is client area.
                    return new IntPtr(NativeMethods.HTCLIENT);

                default:
                    return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
            }
        }
        catch (Exception exception)
        {
            OverlayLog.Write("window procedure failed", exception);
            return IntPtr.Zero;
        }
    }

    private static PointerEventArgs ToPoint(IntPtr lParam)
    {
        var value = (int)lParam.ToInt64();
        var x = (short)(value & 0xFFFF);
        var y = (short)((value >> 16) & 0xFFFF);
        return new PointerEventArgs(x, y);
    }

    private static void EnsureWindowClassRegistered()
    {
        lock (ClassLock)
        {
            if (_classRegistered)
            {
                return;
            }

            var module = NativeMethods.GetModuleHandle(null);
            var windowClass = new NativeMethods.WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
                style = 0x0008, // CS_DBLCLKS - we want double click notifications
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(WindowProcedure),
                hInstance = module,
                lpszClassName = WindowClassName,
            };

            if (NativeMethods.RegisterClassEx(ref windowClass) == 0)
            {
                throw new InvalidOperationException(
                    $"RegisterClassEx failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            _classRegistered = true;
        }
    }

    private delegate IntPtr NativeWindowProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
}

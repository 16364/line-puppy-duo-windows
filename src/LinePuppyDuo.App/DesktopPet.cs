using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Interaction;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Platform.Diagnostics;
using LinePuppyDuo.Platform.Windows;
using LinePuppyDuo.Rendering;
using SkiaSharp;

namespace LinePuppyDuo.App;

/// <summary>
/// Owns the desktop pet overlay: the layered window, the animation engine and
/// the renderer.
/// </summary>
/// <remarks>
/// <para>This is the Windows counterpart of <c>PetOverlayService</c>. The
/// Android version runs the pet inside a foreground service; on Windows the
/// overlay lives on its own render thread (see <see cref="OverlayWindow"/>) and
/// the control panel talks to it through plain method calls - no IPC.</para>
/// <para><b>Threading:</b> the animator is <em>not</em> thread safe. It is only
/// touched from the render thread: the frame callback ticks it and the window
/// procedure (which also runs on the render thread) feeds it input. Anything
/// the UI thread wants to change goes through <see cref="OverlayWindow.Post"/>
/// or one of the thread-safe helpers below.</para>
/// <para>The speech bubble (<see cref="SpeechBubble"/>) and the radial menu
/// (<see cref="RadialMenu"/>) each own their own render thread and their own
/// state. They are never handed the animator; they report back through events
/// that are marshalled onto the WPF dispatcher.</para>
/// </remarks>
public sealed class DesktopPet : IPetOverlay, IDisposable
{
    /// <summary>
    /// How long a press without a release counts as a long press, in
    /// milliseconds. Windows has no "long press" message, so this is timed the
    /// way Android's <c>GestureDetector</c> does.
    /// </summary>
    private const int LongPressMs = 500;

    /// <summary>
    /// Minimum time between two radial menus, in milliseconds. Without it the
    /// right click and the long-press timer could both open the menu for one
    /// gesture.
    /// </summary>
    private const int MenuReopenGuardMs = 400;

    /// <summary>
    /// How long a character switch keeps the pet "busy", in milliseconds.
    /// The switch animation must not be interrupted by the autonomous
    /// scheduler.
    /// </summary>
    private const long SwitchBusyMs = 2500;

    private readonly ArtworkCache _artwork = new();

    /// <summary>
    /// The 3D sprite sheets, or <c>null</c> when the build does not carry
    /// them.
    /// </summary>
    private PuppySpriteSet? _sprites;

    /// <summary>
    /// Whether the pet is drawn with the 3D sheets instead of the flat
    /// cutout artwork.
    /// </summary>
    private volatile bool _use3DArtwork = true;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private OverlayWindow? _window;
    private PetRenderer? _renderer;
    private PetAnimator? _animator;
    private SKBitmap? _bitmap;
    private int _sizePx = 140;
    private double _dpiScale = 1.0;
    private long _lastTickMs;
    private long _lastAnchorRefreshMs;
    private bool _disposed;

    private SpeechBubble? _bubble;
    private RadialMenu? _menu;

    // ---- Cross-thread mirror of the window state -------------------------
    // The render thread owns `_window`; the bubble's locatePet callback and the
    // menu anchor both need the pet's position, which only the render thread
    // knows exactly. These fields are the hand-off: the render thread
    // publishes, the readers copy.

    // Deliberately not `volatile` - C# forbids volatile on a readonly struct. The
    // value is a snapshot used for positioning only, and the real
    // synchronisation for the overlays is OverlayWindow.Post.
    private PetAnchor _anchor;

    /// <summary>
    /// The character the render thread published.
    /// </summary>
    /// <remarks>
    /// C# does allow <c>volatile</c> on an enum whose underlying type is
    /// <c>int</c> (ECMA-334 §15.5.3), so the value is declared that way and
    /// can be read from any thread without a torn read.
    /// </remarks>
    private volatile PuppyCharacter _characterValue = PuppyCharacter.Maltese;

    /// <summary>
    /// The animation state the render thread published, for readers outside
    /// the render thread.
    /// </summary>
    /// <remarks>
    /// The animator itself is not thread safe - it must only be touched by the
    /// render thread - so everything that other threads want to know about it
    /// is mirrored into a volatile field.
    /// </remarks>
    private volatile PuppyState _stateValue = PuppyState.Idle;

    /// <summary>Long-press timer state; drained from the frame callback.</summary>
    private bool _pressPending;
    private long _pressStartMs;

    private long _lastMenuMs = long.MinValue / 2;

    /// <summary>Raised on the UI thread when the pet reports something.</summary>
    public event Action<string>? Notice;

    /// <summary>
    /// Raised when the user double-clicks the pet, asking for the chat window.
    /// </summary>
    /// <remarks>
    /// The pet does not own the chat window - the application does, because the
    /// window needs the WPF dispatcher and the settings store.
    /// </remarks>
    public event Action<DesktopPet>? ChatRequested;

    /// <summary>
    /// True while the pet is really on the screen.
    /// </summary>
    /// <remarks>
    /// The overlay can die without the application noticing it: its render
    /// thread ends and the native window is destroyed with it, while the
    /// managed side still holds the (now dead) overlay object. Answering
    /// "yes" for that state is what made the panel believe the pet was
    /// running while nothing was on the screen - and a start request that
    /// only looked at the handle did nothing at all.
    /// </remarks>
    public bool IsRunning => _window is not null && _window.IsAlive;

    /// <summary>
    /// The character the pet currently shows.
    /// </summary>
    /// <remarks>
    /// Reads the value the render thread published; safe from any thread.
    /// </remarks>
    public PuppyCharacter Character => _characterValue;

    /// <summary>
    /// The character the pet currently shows, read from the value the render
    /// thread published. Unlike <see cref="Character"/> this never touches the
    /// animator, so it is safe to call from any thread.
    /// </summary>
    public PuppyCharacter CurrentCharacter => _characterValue;

    /// <summary>
    /// True while the user is doing something that must not be interrupted:
    /// the radial menu is open, or the chat window is on screen.
    /// </summary>
    /// <remarks>
    /// The autonomous scheduler uses this to keep its hands off while the
    /// user is talking to the pet.
    /// </remarks>
    public bool IsBusy
    {
        get => _isBusy;
        set => _isBusy = value;
    }

    /// <summary>
    /// True for a short while after a character switch was requested. The
    /// switch animation plays on the render thread and must not be
    /// interrupted by the autonomous scheduler.
    /// </summary>
    public bool IsSwitching => Environment.TickCount64 < Interlocked.Read(ref _switchingUntilMs);

    private volatile bool _isBusy;
    private long _switchingUntilMs = long.MinValue;

    /// <summary>
    /// The animation the pet is currently playing.
    /// </summary>
    /// <remarks>
    /// Reads the value the render thread published; safe from any thread.
    /// </remarks>
    public PuppyState State => _stateValue;

    /// <summary>The pet window's current anchor, in physical screen pixels.</summary>
    public PetAnchor Anchor => _anchor;

    /// <summary>
    /// Size of the pet, as a multiplier of the 140dp design size. The control
    /// panel's slider drives this; it is clamped to <c>0.5 .. 1.5</c>.
    /// </summary>
    /// <remarks>
    /// Resizing the layered window means recreating its DIB, which only the
    /// render thread may do - so the value is published here and the render
    /// thread applies it on its next frame, exactly like the animator's own
    /// state.
    /// </remarks>
    public float SizeScale
    {
        get => _sizeScale;
        set
        {
            var clamped = Math.Clamp(value, 0.5f, 1.5f);
            if (Math.Abs(clamped - _sizeScale) < 0.0001f)
            {
                return;
            }

            _sizeScale = clamped;
            _sizeDirty = true;
            PostToRenderThread(ApplySize);
        }
    }

    /// <summary>
    /// Opacity of the pet window, <c>0.3 .. 1.0</c>. Thread-safe: the value goes
    /// straight to <see cref="OverlayWindow.SetAlpha"/>, which applies it to the
    /// layered window's <c>SourceConstantAlpha</c>.
    /// </summary>
    public float Opacity
    {
        get => _opacity;
        set
        {
            var clamped = Math.Clamp(value, 0.3f, 1.0f);
            if (Math.Abs(clamped - _opacity) < 0.0001f)
            {
                return;
            }

            _opacity = clamped;
            _window?.SetAlpha((byte)Math.Clamp(Math.Round(clamped * 255), 0, 255));
        }
    }

    /// <summary>
    /// Whether the pet is drawn with the 3D sprite sheets.
    /// </summary>
    /// <remarks>
    /// The sheets are rendered in Unreal (see <c>Unreal/Tools/rig</c>) and
    /// carry the 13 state animations; the flat artwork only fakes them with
    /// transforms and particles. The switch is applied to the running pet
    /// right away.
    /// </remarks>
    public bool Use3DArtwork
    {
        get => _use3DArtwork;
        set
        {
            _use3DArtwork = value;
            var renderer = _renderer;
            if (renderer is not null)
            {
                renderer.UseSprites = value;
            }
        }
    }

    private volatile float _sizeScale = 1.0f;
    private volatile float _opacity = 1.0f;
    private volatile bool _sizeDirty;

    /// <summary>
    /// Recomputes the window size and asks the overlay to recreate its pixel
    /// buffer. Render thread only.
    /// </summary>
    /// <remarks>
    /// This must never run <em>inside</em> the frame callback: the callback
    /// writes into the pixel buffer it was handed, and recreating that buffer
    /// would leave the callback with a dangling pointer. The size change is
    /// therefore always delivered as a command
    /// (<see cref="PostToRenderThread"/>), which the render thread runs
    /// <em>between</em> two frames.
    /// </remarks>
    private void ApplySize()
    {
        if (!_sizeDirty)
        {
            return;
        }

        _sizeDirty = false;

        var newSize = (int)Math.Round(ArtworkLayout.DesignSize * _dpiScale * _sizeScale);
        newSize = Math.Max(8, newSize);
        if (newSize == _sizePx)
        {
            return;
        }

        _sizePx = newSize;

        // The resize has to take effect before the next frame copies the Skia
        // bitmap into the window's pixel buffer, so that the two have the
        // same size. ResizeNow() runs on this thread, which is the render
        // thread, so it can rebuild the buffer in place.
        _window?.ResizeNow(newSize, newSize);

        // The frame loop also recomputes this each tick, but the anchor and the
        // bubble follow it immediately, so it is updated here as well.
        if (_animator is not null)
        {
            _animator.PixelsPerDesignUnit = _sizePx / ArtworkLayout.DesignSize;
        }
    }

    /// <summary>Starts the overlay.</summary>
    /// <returns>What the request did.</returns>
    public PetStartOutcome Start()
    {
        if (_disposed)
        {
            // A disposed pet must not come back to life: Dispose() already
            // tore down the overlay windows and the render thread, and a new
            // Start() would rebuild all of it with nobody left to release it.
            return PetStartOutcome.Unavailable;
        }

        var rebuilt = false;

        if (_window is not null)
        {
            if (_window.IsAlive)
            {
                // The pet is already on the screen. Saying so is better than
                // silently doing nothing: the caller can tell the user.
                return PetStartOutcome.AlreadyRunning;
            }

            // The overlay died - its render thread ended and the native window
            // went with it. The handle is worthless, so the whole overlay is
            // torn down and built again. This is what turns "the pet
            // vanished and the start button does nothing" into "the pet comes
            // back".
            OverlayLog.Write("pet: the overlay window died, the pet is rebuilt");
            TearDownOverlays();
            rebuilt = true;
        }

        _dpiScale = DisplayMetrics.PrimaryDpiScale;
        _sizeScale = 1.0f;
        _opacity = 1.0f;
        _sizeDirty = false;
        _sizePx = (int)Math.Round(ArtworkLayout.DesignSize * _dpiScale);
        _sprites ??= PuppySpriteSet.TryLoad();

        var window = new OverlayWindow("LinePuppyDuo", _sizePx, _sizePx);
        window.PointerPressed += OnPointerPressed;
        window.PointerMoved += OnPointerMoved;
        window.PointerReleased += OnPointerReleased;
        window.DoubleClicked += OnDoubleClicked;
        window.ContextRequested += OnContextRequested;

        try
        {
            window.Start(OnFrame);
        }
        catch
        {
            // The overlay could not be created: the half built window has to
            // go, otherwise its handle and its event would stay around for
            // the rest of the session.
            window.Dispose();
            throw;
        }

        _window = window;

        var screen = DisplayMetrics.VirtualScreen;

        // Bottom-left, a pet height clear of the bottom edge. The radial menu
        // opens around the pet and needs room on every side; starting in a screen
        // corner left the fan (and its labels) hanging off two edges at once, so
        // the start position keeps the pet well inside the screen.
        var startX = screen.Left + (int)Math.Round(screen.Width * 0.12);
        var startY = screen.Bottom - _sizePx - (int)Math.Round(screen.Height * 0.10);
        startX = Math.Max(screen.Left + _sizePx, startX);
        startY = Math.Max(screen.Top + _sizePx, startY);

        window.MoveTo(startX, startY);
        window.SetVisible(true);
        _anchor = new PetAnchor(startX, startY, _sizePx);

        StartOverlays();

        // Welcome nudge so the user sees the pet is alive.
        PostToRenderThread(() => _animator?.PlayState(PuppyState.Happy, 1800L));

        return rebuilt ? PetStartOutcome.Rebuilt : PetStartOutcome.Started;
    }

    /// <summary>Stops the overlay.</summary>
    public void Stop() => TearDownOverlays();

    /// <summary>Takes the bubble, the menu and the overlay window down.</summary>
    private void TearDownOverlays()
    {
        _bubble?.Dispose();
        _bubble = null;
        _menu?.Dispose();
        _menu = null;

        _window?.Dispose();
        _window = null;
        _animator = null;
    }

    /// <summary>Switches to the other character, with the cloud "poof" effect.</summary>
    public void SwitchCharacter()
    {
        SwitchTo(PuppyCharacterInfo.Other(CurrentCharacter));
    }

    /// <summary>
    /// Switches to a specific character, with the cloud "poof" effect.
    /// </summary>
    /// <remarks>
    /// The chat window offers both characters, so the switch has to be able to
    /// name the target instead of always toggling.
    /// </remarks>
    public void SwitchTo(PuppyCharacter character)
    {
        if (character == CurrentCharacter)
        {
            return;
        }

        // The switch animation plays on the render thread and must not be
        // interrupted by the autonomous scheduler, so the pet is marked busy
        // for a moment.
        Interlocked.Exchange(ref _switchingUntilMs, Environment.TickCount64 + SwitchBusyMs);

        PostToRenderThread(() =>
        {
            if (_animator is null)
            {
                return;
            }

            _animator.SwitchCharacter(character);
            _characterValue = _animator.Character;
        });
    }

    /// <summary>
    /// Sets the character without the "poof" effect.
    /// </summary>
    /// <remarks>
    /// The pet starts with the Maltese and only adopts the persisted
    /// character when the panel says so - the cloud of smoke that comes with
    /// a switch would be noise on every start. The character is published
    /// right away, so a pet that has not drawn its first frame yet picks it
    /// up when the animator is built.
    /// </remarks>
    /// <param name="character">The character that has to be on screen.</param>
    public void SetCharacter(PuppyCharacter character)
    {
        _characterValue = character;
        PostToRenderThread(() =>
        {
            if (_animator is null)
            {
                // The animator is built on the first frame with the character
                // that is already published, so there is nothing to do.
                return;
            }

            _animator.SetCharacter(character);
            _characterValue = _animator.Character;
        });
    }

    /// <summary>Plays one of the 13 animations, for the control-panel preview.</summary>
    public void Preview(PuppyState state) =>
        PostToRenderThread(() => _animator?.PlayState(state));

    /// <summary>
    /// Shows a line of text in the speech bubble. Thread-safe; the bubble types
    /// it out.
    /// </summary>
    /// <param name="text">The text to say.</param>
    /// <param name="streaming">
    /// True while the text is still growing. The bubble then replaces the
    /// typewriter text instead of restarting it, so the answer appears word by
    /// word as the model produces it.
    /// </param>
    public void Say(string text, bool streaming = false) =>
        _bubble?.Show(text, streaming);

    /// <summary>Opens the radial menu around the pet. Thread-safe.</summary>
    public void ShowMenu()
    {
        // The radial menu covers the whole screen, so the bubble must not float
        // on top of the scrim - the Kotlin service hides the bubble first.
        _bubble?.Hide(animate: false);

        var anchor = _anchor;
        _menu?.Show(
            anchor.X + (anchor.Size / 2f),
            anchor.Y + (anchor.Size / 2f),
            (PuppyCharacter)_characterValue);
    }

    /// <summary>Closes the radial menu. Thread-safe.</summary>
    public void DismissMenu() => _menu?.Dismiss();

    /// <summary>
    /// Moves the pet to a screen position, in physical pixels. Thread-safe; the
    /// anchor is republished on the next frame.
    /// </summary>
    /// <param name="x">Left edge of the pet window.</param>
    /// <param name="y">Top edge of the pet window.</param>
    public void MoveTo(int x, int y)
    {
        _anchor = new PetAnchor(x, y, _sizePx);
        _window?.MoveTo(x, y);
    }

    private void PostToRenderThread(Action action) => _window?.Post(action);

    // ---- Overlay wiring ---------------------------------------------------

    private void StartOverlays()
    {
        var scale = _dpiScale;

        var bubble = new SpeechBubble();
        bubble.Start(() => _anchor, scale);
        _bubble = bubble;

        var menu = new RadialMenu();
        menu.Selected += OnMenuSelected;
        menu.Start(scale);
        _menu = menu;
    }

    /// <summary>
    /// Raised on the radial menu's render thread. Every branch either posts back
    /// to the pet's render thread through a thread-safe helper or only reads the
    /// published character, so the animator is never touched here.
    /// </summary>
    private void OnMenuSelected(MenuAction action)
    {
        switch (action)
        {
            case MenuAction.Chat:
                // The floating chat input is not ported yet.
                _bubble?.Show("聊天窗待接入");
                InvokeNotice("菜单：聊天（聊天窗待接入）");
                break;

            case MenuAction.SwitchPartner:
                SwitchCharacter();
                InvokeNotice("菜单：换伙伴");
                break;

            case MenuAction.Feed:
                Preview(PuppyState.Eat);
                _bubble?.Show("骨头！本小狗开动啦～");
                InvokeNotice("菜单：喂食");
                break;

            case MenuAction.Pat:
                Preview(PuppyState.Happy);
                _bubble?.Show("摸摸头，好开心！");
                InvokeNotice("菜单：摸摸头");
                break;

            case MenuAction.Sleep:
                Preview(PuppyState.Sleep);
                InvokeNotice("菜单：睡觉");
                break;

            case MenuAction.Collapse:
                _bubble?.Show("收起贴边待接入");
                InvokeNotice("菜单：收起贴边（待接入）");
                break;
        }
    }

    /// <summary>Marshals a <see cref="Notice"/> onto the UI thread.</summary>
    private void InvokeNotice(string message)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Notice?.Invoke(message);
            return;
        }

        dispatcher.BeginInvoke(
            DispatcherPriority.Normal,
            new Action(() => Notice?.Invoke(message)));
    }

    /// <summary>Marshals a <see cref="ChatRequested"/> onto the UI thread.</summary>
    private void InvokeChatRequested()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            ChatRequested?.Invoke(this);
            return;
        }

        dispatcher.BeginInvoke(
            DispatcherPriority.Normal,
            new Action(() => ChatRequested?.Invoke(this)));
    }

    // ---- Input (already on the render thread) ----------------------------

    /// <summary>
    /// How far the cursor has to travel before the press becomes a drag.
    /// </summary>
    /// <remarks>
    /// The Android original uses 10dp as well, so a click that jitters a
    /// little does not drag the pet away.
    /// </remarks>
    private const float DragThresholdPx = 10f;

    private bool _dragging;
    private int _dragAnchorScreenX;
    private int _dragAnchorScreenY;
    private int _dragAnchorWindowX;
    private int _dragAnchorWindowY;

    private void OnPointerPressed(PointerEventArgs args)
    {
        var animator = _animator;
        if (animator is null)
        {
            return;
        }

        // Arm the long-press timer; the frame callback fires it if no release
        // arrives in time. This is the Windows stand-in for Android's long press.
        _pressPending = true;
        _pressStartMs = _clock.ElapsedMilliseconds;

        // Capture the mouse right away. The pet is only 140 pixels wide, so a
        // drag that starts moving would leave the window immediately - and
        // without the capture no further move messages would arrive, leaving
        // the drag threshold unreachable. Android's touch handling captures
        // the gesture implicitly; Windows needs to be told.
        _window?.CapturePointer();

        // Remember where the drag would start. The pet is only dragged once
        // the cursor has travelled far enough.
        var (cursorX, cursorY) = OverlayWindow.CursorPosition();
        _dragAnchorScreenX = cursorX;
        _dragAnchorScreenY = cursorY;
        _dragAnchorWindowX = _anchor.X;
        _dragAnchorWindowY = _anchor.Y;
        _dragging = false;
    }

    private void OnPointerMoved(PointerEventArgs args)
    {
        var (cursorX, cursorY) = OverlayWindow.CursorPosition();

        if (_dragging)
        {
            // The drag has started: the pet follows the cursor.
            var nx = _dragAnchorWindowX + (cursorX - _dragAnchorScreenX);
            var ny = _dragAnchorWindowY + (cursorY - _dragAnchorScreenY);
            MoveTo(nx, ny);
            return;
        }

        if (!_pressPending)
        {
            return;
        }

        var dx = cursorX - _dragAnchorScreenX;
        var dy = cursorY - _dragAnchorScreenY;

        if (Math.Abs(dx) < DragThresholdPx && Math.Abs(dy) < DragThresholdPx)
        {
            return;
        }

        // Past the threshold: this is a drag, not a click.
        _dragging = true;
        _pressPending = false;

        PostToRenderThread(() => _animator?.SetDragged(true));

        // Move the pet to where the cursor already is, so the pet does not
        // jump by the threshold distance when the drag begins.
        MoveTo(
            _dragAnchorWindowX + dx,
            _dragAnchorWindowY + dy);
    }

    private void OnPointerReleased(PointerEventArgs args)
    {
        _pressPending = false;

        // Every press takes the mouse capture (see OnPointerPressed). A click
        // that never became a drag used to return here without giving it back,
        // so the pet kept swallowing the pointer after a burst of clicks.
        // Release it for both the click and the drag paths.
        _window?.ReleasePointer();

        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        PostToRenderThread(() => _animator?.SetDragged(false));

        // Snap to the nearest screen edge, exactly like the Android version.
        var (cursorX, cursorY) = OverlayWindow.CursorPosition();
        var windowX = _dragAnchorWindowX + (cursorX - _dragAnchorScreenX);
        var windowY = _dragAnchorWindowY + (cursorY - _dragAnchorScreenY);

        var screen = DisplayMetrics.VirtualScreen;
        var snappedX = OverlayGeometry.SnapXToNearestEdge(
            windowX - screen.Left,
            _sizePx,
            screen.Width);
        var finalX = screen.Left + snappedX;
        // The lower bound has to be ordered against the upper one: when the
        // virtual screen is shorter than the pet (an unusual multi-monitor
        // layout), `screen.Bottom - _sizePx` is above `screen.Top` and
        // Math.Clamp throws for min > max. That exception would escape the
        // native window procedure and terminate the process.
        var maxY = Math.Max(screen.Top, screen.Bottom - _sizePx);
        var finalY = Math.Clamp(windowY, screen.Top, maxY);

        MoveTo(finalX, finalY);
        InvokeNotice("挪了个窝～");
    }

    private void OnDoubleClicked()
    {
        // A double click is two presses with no long press in between; make sure
        // the timer cannot open the menu afterwards.
        _pressPending = false;

        // The chat window is opened by whoever owns the panel (the
        // application), so the pet only reports the gesture.
        InvokeChatRequested();
    }

    private void OnContextRequested()
    {
        _pressPending = false;
        OpenMenuFromGesture();
    }

    private void OpenMenuFromGesture()
    {
        var nowMs = _clock.ElapsedMilliseconds;
        if (nowMs - _lastMenuMs < MenuReopenGuardMs)
        {
            return;
        }

        _lastMenuMs = nowMs;
        ShowMenu();
        InvokeNotice("右键：弹出环形菜单");
    }

    /// <summary>Fires the long-press gesture once the button has been held long enough.</summary>
    private void TickLongPress(long nowMs)
    {
        if (!_pressPending || nowMs - _pressStartMs < LongPressMs)
        {
            return;
        }

        _pressPending = false;
        OpenMenuFromGesture();
    }

    // ---- Pet window geometry ---------------------------------------------

    /// <summary>
    /// Re-reads the pet window's on-screen rectangle and publishes it.
    /// </summary>
    /// <remarks>
    /// <see cref="OverlayWindow"/> keeps its position privately (it has to:
    /// <c>UpdateLayeredWindow</c> takes it as the destination point), so the only
    /// way to learn where the pet actually is after a drag is to ask the window
    /// manager. <c>GetWindowRect</c> is a syscall, so this runs a handful of
    /// times a second rather than every frame; the bubble throttles its own
    /// re-measure to 16 ms on top of that.
    /// </remarks>
    private void RefreshAnchor(long nowMs)
    {
        if (nowMs - _lastAnchorRefreshMs < 16)
        {
            return;
        }

        _lastAnchorRefreshMs = nowMs;

        var handle = _window?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero || !GetWindowRect(handle, out var rect))
        {
            return;
        }

        _anchor = new PetAnchor(rect.Left, rect.Top, Math.Max(1, rect.Right - rect.Left));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out WindowRect lpRect);

    // ---- Rendering (render thread) ---------------------------------------

    private void OnFrame(IntPtr pixels, int stride)
    {
        // State timers run on the absolute clock; only the animation phase
        // accumulates a clamped delta. The very first frame must not advance at
        // all, otherwise the breathing phase jumps on start-up.
        var nowMs = _clock.ElapsedMilliseconds;
        var dtMs = _lastTickMs == 0L
            ? 0
            : (int)Math.Clamp(nowMs - _lastTickMs, 0L, PetAnimator.MaxFrameDeltaMs);
        _lastTickMs = nowMs;

        TickLongPress(nowMs);

        // The animator is rebuilt after a stop/start cycle, so it has to
        // start with the character the pet is currently showing - otherwise
        // the pet would flash the default character until the next frame
        // overwrote it.
        _animator ??= new PetAnimator(_characterValue);
        _renderer ??= new PetRenderer(_artwork, _sprites) { UseSprites = _use3DArtwork };

        // The dirty-frame check needs to know how many physical pixels one
        // design unit covers, otherwise its "one pixel" threshold is wrong.
        _animator.PixelsPerDesignUnit = _sizePx / ArtworkLayout.DesignSize;

        _animator.Tick(nowMs, dtMs);
        var frame = _animator.BuildFrame();

        // Publish where the pet is and which character and state it is. Only
        // the start-up placement is known to the UI thread; every later move
        // happens here. The mirrors are volatile so the UI thread and the
        // schedulers can read them without touching the animator.
        RefreshAnchor(nowMs);
        _characterValue = frame.Character;
        _stateValue = frame.State;
        _bubble?.Follow(_anchor);

        var bitmap = EnsureBitmap();
        using (var canvas = new SKCanvas(bitmap))
        {
            _renderer.Draw(canvas, _sizePx, _sizePx, frame, _dpiScale);
        }

        // Snapshot what was drawn so the next tick can tell whether anything
        // actually changed.
        _animator.CommitFrame();

        // The layered window expects BGRA with premultiplied alpha, which is
        // exactly what the Skia bitmap holds, so this is a straight copy.
        //
        // The copy is clamped to what the window's pixel buffer can really
        // hold: the window is resized through the command queue, so for a
        // frame or two it can still be the old size while the bitmap is
        // already the new one. Copying the whole bitmap then would run past
        // the end of the DIB and corrupt the GDI heap.
        PixelBufferWriter.Copy(bitmap, pixels, stride, _window?.PixelHeight ?? 0);
    }

    private SKBitmap EnsureBitmap()
    {
        if (_bitmap is not null && _bitmap.Width == _sizePx && _bitmap.Height == _sizePx)
        {
            return _bitmap;
        }

        _bitmap?.Dispose();
        _bitmap = new SKBitmap(
            new SKImageInfo(_sizePx, _sizePx, SKColorType.Bgra8888, SKAlphaType.Premul));
        return _bitmap;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // The render thread draws with the renderer, the bitmap and the
        // artwork, so it has to be gone before those are released. Stop()
        // deliberately does not wait for it - that is what kept the panel
        // from freezing - so the wait happens here, on the way out.
        var window = _window;
        Stop();
        window?.WaitForExit(TimeSpan.FromSeconds(5));

        // The renderer owns two native Skia paths. Stop() tore the render
        // thread down, so nothing can draw with them any more and they can
        // be released right away instead of waiting for the finalizer.
        _renderer?.Dispose();
        _renderer = null;

        _bitmap?.Dispose();
        _bitmap = null;
        _artwork.Dispose();

        // The sprite sheets hold native Skia bitmaps.
        _sprites?.Dispose();
        _sprites = null;
    }
}

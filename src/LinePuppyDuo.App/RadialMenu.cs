using LinePuppyDuo.Core.Interaction;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Platform.Diagnostics;
using LinePuppyDuo.Platform.Windows;
using LinePuppyDuo.Rendering;
using SkiaSharp;

namespace LinePuppyDuo.App;

/// <summary>
/// The six actions of the radial quick menu, in the order of the Kotlin
/// <c>RadialMenuOverlay.Action</c> enum.
/// </summary>
/// <remarks>
/// The ordinal order is part of the contract: it is what maps a button index of
/// <see cref="RadialLayoutResult.Buttons"/> onto an action.
/// </remarks>
public enum MenuAction
{
    /// <summary>Open the chat input.</summary>
    Chat,

    /// <summary>Switch to the other character.</summary>
    SwitchPartner,

    /// <summary>Feed the pet a bone.</summary>
    Feed,

    /// <summary>Pat the pet on the head.</summary>
    Pat,

    /// <summary>Put the pet to sleep / wake it up.</summary>
    Sleep,

    /// <summary>Collapse the pet into a side tab.</summary>
    Collapse,
}

/// <summary>
/// The radial quick menu: a full-screen transparent window that dims the
/// desktop and fans six buttons out around the pet.
/// </summary>
/// <remarks>
/// <para>
/// This is the Windows counterpart of <c>RadialMenuOverlay</c> plus its
/// <c>RadialMenuView</c>. The Kotlin version adds a <c>MATCH_PARENT</c> overlay
/// window to the <c>WindowManager</c>; here the overlay is a single
/// <see cref="OverlayWindow"/> that covers the virtual desktop, is created once
/// and is shown or hidden on demand.
/// </para>
///
/// <para><b>Why one full-screen window instead of one per button</b>: the
/// Android view paints everything on one canvas and hit-tests in
/// <c>onTouchEvent</c>. Layered windows are per-pixel transparent, so the same
/// approach works here and keeps the scrim, the anchor dot and the buttons in a
/// single picture that fades in and out atomically.</para>
///
/// <para><b>Threading.</b> All mutable state belongs to the menu window's
/// render thread. The public methods and the pointer events (which
/// <see cref="OverlayWindow"/> raises on that same thread) run there, and
/// nothing here touches <c>PetAnimator</c>. The <see cref="Selected"/> event is
/// therefore raised on the render thread - the subscriber marshals.</para>
/// </remarks>
public sealed class RadialMenu : IDisposable
{
    /// <summary>Length of the fade-in, in milliseconds.</summary>
    public const int FadeInMs = 140;

    /// <summary>Length of the fade-out after an action is picked, in milliseconds.</summary>
    public const int FadeOutMs = 100;

    private readonly RadialMenuRenderer _renderer = new();
    private readonly OverlayWindow _window;

    private SKBitmap? _bitmap;
    private int _bitmapWidth;
    private int _bitmapHeight;

    private RadialLayoutResult? _layout;
    private FanFit _fit;
    private PixelRect _screen;
    private float _scale = 1f;
    private PuppyCharacter _character = PuppyCharacter.Maltese;

    private bool _visible;
    private int _pressedIndex = -1;
    private float _anchorX;
    private float _anchorY;

    private long _fadeStartMs;
    private long _fadeDurationMs;
    private int _alpha;

    private volatile bool _openRequested;
    private volatile float _openAnchorX;
    private volatile float _openAnchorY;
    private volatile PuppyCharacter _openCharacter;
    private volatile bool _closeRequested;

    private bool _disposed;
    private bool _started;

    /// <summary>Creates the menu. The window itself appears on <see cref="Start"/>.</summary>
    public RadialMenu() => _window = new OverlayWindow("LinePuppyDuoRadialMenu", 1, 1);

    /// <summary>True while the menu is on screen. Render-thread writer, so a hint only.</summary>
    public bool IsShowing => _visible;

    /// <summary>
    /// Raised on the render thread when the user picks a button, after the menu
    /// has closed itself. The subscriber marshals to the UI thread.
    /// </summary>
    public event Action<MenuAction>? Selected;

    /// <summary>
    /// Creates the full-screen window and starts its render thread.
    /// </summary>
    /// <param name="dpiScale">The dpi scale factor; <c>1.0</c> means "1dp == 1px".</param>
    public void Start(double dpiScale)
    {
        if (_started)
        {
            throw new InvalidOperationException("The radial menu has already been started.");
        }

        _started = true;
        _scale = dpiScale <= 0 ? 1f : (float)dpiScale;

        _screen = DisplayMetrics.VirtualScreen;
        if (_screen.Width <= 0 || _screen.Height <= 0)
        {
            _screen = DisplayMetrics.PrimaryScreen;
        }

        _bitmap = new SKBitmap(new SKImageInfo(
            Math.Max(1, _screen.Width),
            Math.Max(1, _screen.Height),
            SKColorType.Bgra8888,
            SKAlphaType.Premul));
        _bitmapWidth = _bitmap.Width;
        _bitmapHeight = _bitmap.Height;

        _window.PointerPressed += OnPointerPressed;
        _window.PointerMoved += OnPointerMoved;
        _window.PointerReleased += OnPointerReleased;
        _window.ContextRequested += RequestClose;

        _window.Start(OnFrame);

        // The window exists from here on and is moved onto the virtual desktop,
        // but stays hidden until the first Show.
        _window.Post(() =>
        {
            _window.MoveTo(_screen.Left, _screen.Top);
            _window.Resize(_bitmapWidth, _bitmapHeight);
            _window.SetVisible(false);
        });
    }

    /// <summary>
    /// Opens the menu around <paramref name="anchorX"/>/<paramref name="anchorY"/>.
    /// </summary>
    /// <param name="anchorX">Anchor X, in physical screen pixels (absolute).</param>
    /// <param name="anchorY">Anchor Y, in physical screen pixels (absolute).</param>
    /// <param name="character">The character whose body colour the dot uses.</param>
    public void Show(float anchorX, float anchorY, PuppyCharacter character)
    {
        if (_disposed || !_started)
        {
            return;
        }

        _openAnchorX = anchorX;
        _openAnchorY = anchorY;
        _openCharacter = character;
        _closeRequested = false;
        _openRequested = true;
        _window.Post(ApplyOpenRequest);
    }

    /// <summary>Closes the menu, playing the short fade-out.</summary>
    public void Dismiss()
    {
        if (_disposed || !_started)
        {
            return;
        }

        RequestClose();
    }

    private void RequestClose()
    {
        _openRequested = false;
        _closeRequested = true;
        _window.Post(ApplyCloseRequest);
    }

    // ---- Render thread: requests -----------------------------------------

    private void ApplyOpenRequest()
    {
        if (!_openRequested)
        {
            return;
        }

        _openRequested = false;

        // Re-read the desktop bounds: the user may have plugged a monitor in
        // since the window was created.
        var screen = DisplayMetrics.VirtualScreen;
        if (screen.Width > 0 && screen.Height > 0 && screen != _screen)
        {
            _screen = screen;
            EnsureBitmap(_screen.Width, _screen.Height);
            _windowX = _screen.Left;
            _windowY = _screen.Top;
        }

        _character = _openCharacter;
        _anchorX = _openAnchorX - _screen.Left;
        _anchorY = _openAnchorY - _screen.Top;
        _pressedIndex = -1;

        _layout = RadialLayout.Compute(
            width: _bitmapWidth,
            height: _bitmapHeight,
            anchorX: _anchorX,
            anchorY: _anchorY,
            scale: _scale);

        // RadialLayout only guarantees that the menu *centre* is inside the safe
        // area; the six buttons on the orbit plus their labels can still hang off
        // the screen when the pet sits in a corner. Shift the whole drawing down
        // into view, then, if the fan still cannot be made to fit, shrink it.
        _fit = FitFanIntoWindow(_layout, _scale, _bitmapWidth, _bitmapHeight);
        _layout = _fit.Layout;

        _visible = true;
        _fadeStartMs = _clock.ElapsedMilliseconds;
        _fadeDurationMs = FadeInMs;
        _alpha = 0;

        _windowWidth = _bitmapWidth;
        _windowHeight = _bitmapHeight;
        _windowVisible = true;
    }

    private void ApplyCloseRequest()
    {
        if (!_closeRequested)
        {
            return;
        }

        _closeRequested = false;
        BeginFadeOut();
    }

    private void BeginFadeOut()
    {
        if (!_visible)
        {
            return;
        }

        _pressedIndex = -1;
        _fadeStartMs = _clock.ElapsedMilliseconds;
        _fadeDurationMs = FadeOutMs;
    }

    // ---- Render thread: fitting the fan onto the screen ------------------

    /// <summary>
    /// How a fan was made to fit: the layout to draw, plus the scale applied to
    /// the orbit geometry and where the pet's anchor dot ended up.
    /// </summary>
    /// <param name="Layout">The (possibly translated / shrunk) layout to draw.</param>
    /// <param name="AnchorX">Anchor dot X, in window pixels.</param>
    /// <param name="AnchorY">Anchor dot Y, in window pixels.</param>
    private readonly record struct FanFit(RadialLayoutResult Layout, float AnchorX, float AnchorY);

    /// <summary>
    /// Translates (and, when that is not enough, shrinks) the fan so that every
    /// button and every label is inside the overlay window.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="RadialLayout.Compute"/> guarantees that the <em>menu centre</em>
    /// is in the safe area, but the six buttons on the orbit plus their labels
    /// form a box roughly <c>2 * (orbit + buttonRadius + label)</c> wide and can
    /// still hang off the screen when the pet sits near a corner or an edge.
    /// The Kotlin original gets away with it because a phone is tall and the pet
    /// is normally well inside it.
    /// </para>
    /// <para>
    /// The layout module is a ported 1:1 unit that must not change, so the
    /// correction happens here: compute the box the fan actually occupies, shift
    /// it into view, and - if the screen is genuinely too small for it - shrink
    /// the orbit and button radius until it fits. Only then is nothing clipped.
    /// </para>
    /// </remarks>
    private static FanFit FitFanIntoWindow(
        RadialLayoutResult layout,
        float scale,
        int width,
        int height)
    {
        const float margin = 4f;

        var fit = new FanFit(layout, layout.MenuCenterX, layout.MenuCenterY);
        var fitted = Fit(fit);
        if (fitted is null)
        {
            // Shrink until it fits. A handful of 10% steps is enough for any
            // real desktop; the loop stops as soon as the box is inside.
            for (var shrink = 0.9f; shrink >= 0.4f; shrink -= 0.1f)
            {
                var scaled = ScaleLayout(layout, shrink, scale);
                fit = new FanFit(scaled, layout.MenuCenterX, layout.MenuCenterY);
                fitted = Fit(fit);
                if (fitted is not null)
                {
                    break;
                }
            }
        }

        return fitted ?? fit;

        FanFit? Fit(FanFit candidate)
        {
            var bounds = FanBounds(candidate.Layout, candidate.AnchorX, candidate.AnchorY, scale);
            if (bounds.Width > width - (margin * 2) || bounds.Height > height - (margin * 2))
            {
                return null;
            }

            var dx = 0f;
            var dy = 0f;
            if (bounds.Left < margin)
            {
                dx = margin - bounds.Left;
            }
            else if (bounds.Right > width - margin)
            {
                dx = (width - margin) - bounds.Right;
            }

            if (bounds.Top < margin)
            {
                dy = margin - bounds.Top;
            }
            else if (bounds.Bottom > height - margin)
            {
                dy = (height - margin) - bounds.Bottom;
            }

            if (dx == 0f && dy == 0f)
            {
                return candidate;
            }

            return candidate with
            {
                Layout = TranslateLayout(candidate.Layout, dx, dy),
                AnchorX = candidate.AnchorX + dx,
                AnchorY = candidate.AnchorY + dy,
            };
        }
    }

    /// <summary>
    /// The box the fan occupies: every button circle plus every label's ink.
    /// </summary>
    /// <remarks>
    /// The label geometry has to match <c>RadialMenuRenderer</c>, so it is asked
    /// for rather than recomputed here - one source of truth means the fit can
    /// never disagree with what is painted.
    /// </remarks>
    private static SKRect FanBounds(
        RadialLayoutResult layout,
        float anchorX,
        float anchorY,
        float scale)
    {
        using var labelPaint = OverlayText.CreatePaint(
            OverlayText.Normal,
            RadialMenuStyle.LabelSizeDp * scale,
            SKColors.Black,
            SKTextAlign.Center);

        var metrics = labelPaint.FontMetrics;

        // The anchor dot only widens the box, never narrows it, so it starts the
        // bounds and the buttons grow them from there.
        var left = anchorX - (RadialMenuStyle.AnchorRadiusDp * scale);
        var top = anchorY - (RadialMenuStyle.AnchorRadiusDp * scale);
        var right = anchorX + (RadialMenuStyle.AnchorRadiusDp * scale);
        var bottom = anchorY + (RadialMenuStyle.AnchorRadiusDp * scale);

        for (var index = 0; index < layout.Buttons.Count; index++)
        {
            var button = layout.Buttons[index];
            var label = RadialMenuRenderer.PlaceLabel(
                layout, index, labelPaint, int.MaxValue / 4, int.MaxValue / 4);
            var halfWidth = OverlayText.MeasureText(
                RadialMenuStyle.Items[index].Label, labelPaint, OverlayText.Normal) / 2f;

            left = Math.Min(left, Math.Min(button.CenterX - layout.ButtonRadius, label.CenterX - halfWidth));
            right = Math.Max(right, Math.Max(button.CenterX + layout.ButtonRadius, label.CenterX + halfWidth));
            top = Math.Min(top, Math.Min(button.CenterY - layout.ButtonRadius, label.BaselineY + metrics.Ascent));
            bottom = Math.Max(bottom, Math.Max(button.CenterY + layout.ButtonRadius, label.BaselineY + metrics.Descent));
        }

        return new SKRect(left, top, right, bottom);
    }

    private static RadialLayoutResult TranslateLayout(RadialLayoutResult layout, float dx, float dy)
    {
        var buttons = new RadialButtonLayout[layout.Buttons.Count];
        for (var index = 0; index < buttons.Length; index++)
        {
            var b = layout.Buttons[index];
            buttons[index] = b with { CenterX = b.CenterX + dx, CenterY = b.CenterY + dy, LabelY = b.LabelY + dy };
        }

        return layout with
        {
            MenuCenterX = layout.MenuCenterX + dx,
            MenuCenterY = layout.MenuCenterY + dy,
            Buttons = buttons,
        };
    }

    private static RadialLayoutResult ScaleLayout(RadialLayoutResult layout, float factor, float scale)
    {
        var buttonRadius = RadialLayout.ButtonRadiusDp * scale * factor;
        var orbitRadius = RadialLayout.OrbitRadiusDp * scale * factor;

        var buttons = new RadialButtonLayout[layout.Buttons.Count];
        for (var index = 0; index < buttons.Length; index++)
        {
            var angle = layout.Buttons[index].Angle;
            var x = layout.MenuCenterX + ((float)Math.Cos(angle) * orbitRadius);
            var y = layout.MenuCenterY + ((float)Math.Sin(angle) * orbitRadius);
            buttons[index] = new RadialButtonLayout(x, y, angle, y + buttonRadius + (15f * scale));
        }

        return layout with
        {
            ButtonRadius = buttonRadius,
            OrbitRadius = orbitRadius,
            Buttons = buttons,
        };
    }

    // ---- Pointer handling (render thread) --------------------------------

    private void OnPointerPressed(PointerEventArgs args)
    {
        if (!_visible || _layout is null)
        {
            return;
        }

        _pressedIndex = RadialMenuRenderer.HitTest(_layout, args.X, args.Y, _scale);
    }

    private void OnPointerMoved(PointerEventArgs args)
    {
        if (!_visible || _layout is null)
        {
            return;
        }

        // Hover feedback is the pressed state of the Kotlin view while the
        // pointer is down; tracking the hover is strictly better than leaving a
        // stale highlight behind.
        var next = RadialMenuRenderer.HitTest(_layout, args.X, args.Y, _scale);
        if (next != _pressedIndex)
        {
            _pressedIndex = next;
        }
    }

    private void OnPointerReleased(PointerEventArgs args)
    {
        if (!_visible || _layout is null)
        {
            return;
        }

        var index = RadialMenuRenderer.HitTest(_layout, args.X, args.Y, _scale);

        // The Kotlin rule: the release only counts when it lands on the same
        // button that was pressed. Anything else - a drag off the button, or a
        // click on the scrim - dismisses the menu.
        var pressed = _pressedIndex;
        _pressedIndex = -1;

        if (index >= 0 && index < RadialMenuStyle.ItemCount && index == pressed)
        {
            BeginFadeOut();
            Selected?.Invoke((MenuAction)index);
            return;
        }

        BeginFadeOut();
    }

    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    // ---- Render thread: frame --------------------------------------------

    private void OnFrame(IntPtr pixels, int stride)
    {
        var nowMs = _clock.ElapsedMilliseconds;

        if (_visible)
        {
            _alpha = AdvanceFade(nowMs);
            if (_alpha <= 0 && nowMs - _fadeStartMs >= _fadeDurationMs)
            {
                _visible = false;
                _windowVisible = false;
            }
        }

        // The window buffer is only valid at the size the window currently has.
        // The menu keeps a full-screen bitmap while the window is still the 1x1
        // surface created at start-up, so every write below is bounded by the
        // window, never by the bitmap.
        var bufferHeight = _window.PixelHeight;

        if (!_visible || bufferHeight <= 1)
        {
            // The window covers the whole screen, so clearing its buffer means
            // touching fifteen megabytes - sixty times a second, for a window
            // that nobody can see. A hidden window shows nothing, so the
            // stale pixels are harmless; the first frame after it is shown
            // paints the whole picture anyway.
            if (bufferHeight > 1 && _window.IsVisible)
            {
                ClearBuffer(pixels, stride);
            }
        }
        else
        {
            Paint(pixels, stride);
        }

        // Queued resize / show / move commands must be applied even on a frame
        // that paints nothing, otherwise the window would never reach the size
        // that makes painting possible.
        ApplyWindowCommands();
    }

    private int AdvanceFade(long nowMs)
    {
        var elapsed = nowMs - _fadeStartMs;
        if (elapsed >= _fadeDurationMs)
        {
            return _fadeDurationMs == FadeOutMs ? 0 : 255;
        }

        var t = elapsed / (double)_fadeDurationMs;
        return _fadeDurationMs == FadeOutMs
            ? (int)Math.Round(255.0 * (1.0 - t))
            : (int)Math.Round(255.0 * t);
    }

    // ---- Render thread: painting -----------------------------------------

    private void Paint(IntPtr pixels, int stride)
    {
        var bitmap = _bitmap;
        var layout = _layout;
        if (bitmap is null || layout is null)
        {
            ClearBuffer(pixels, stride);
            return;
        }

        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);

            _renderer.Draw(
                canvas,
                bitmap.Width,
                bitmap.Height,
                layout,
                _fit.AnchorX,
                _fit.AnchorY,
                _character,
                _pressedIndex,
                _scale);
        }

        // The fade is applied to the whole window instead of to a canvas
        // layer. A layer over the full screen is allocated - and composited -
        // on every single frame: fifteen megabytes sixty times a second for a
        // picture that does not even change. The window opacity does the same
        // job for free, and it is exactly what the Android view fades.
        _window.SetAlpha((byte)Math.Clamp(_alpha, 0, 255));

        unsafe
        {
            // Copy at most what the window's buffer can hold. The window is
            // resized through Post(), so for the frames between "menu opened"
            // and "resize applied" the buffer is still 1x1 while the bitmap is
            // already full-screen; copying the bitmap size there wrote off the
            // end of the DIB and crashed the CLR.
            PixelBufferWriter.Copy(bitmap, pixels, stride, _window.PixelHeight);
        }
    }

    /// <summary>
    /// Clears the overlay's pixel buffer.
    /// </summary>
    /// <remarks>
    /// The size must come from the <em>window</em>, not from the Skia bitmap: the
    /// menu keeps a full-screen bitmap while it is hidden, but the layered window
    /// is only 1x1 until the first show. Writing the bitmap's size through the
    /// window's stride ran off the end of the buffer and killed the process with
    /// an internal CLR error.
    /// </remarks>
    private void ClearBuffer(IntPtr pixels, int stride) =>
        PixelBufferWriter.Clear(pixels, stride, _window.PixelHeight);

    // ---- Window command queue (render thread) ----------------------------

    private int _windowX = int.MinValue;
    private int _windowY = int.MinValue;
    private int _windowWidth;
    private int _windowHeight;
    private bool? _windowVisible;

    private void EnsureBitmap(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (_bitmap is not null && _bitmap.Width == width && _bitmap.Height == height)
        {
            return;
        }

        _bitmap?.Dispose();
        _bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        _bitmapWidth = width;
        _bitmapHeight = height;
        _windowWidth = width;
        _windowHeight = height;
    }

    private void ApplyWindowCommands()
    {
        if (_windowVisible is { } visible)
        {
            _windowVisible = null;
            _window.SetVisible(visible);
        }

        if (_windowWidth > 0 && _windowHeight > 0)
        {
            _window.Resize(_windowWidth, _windowHeight);
            _windowWidth = 0;
            _windowHeight = 0;
        }

        if (_windowX != int.MinValue && _windowY != int.MinValue)
        {
            _window.MoveTo(_windowX, _windowY);
            _windowX = int.MinValue;
            _windowY = int.MinValue;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _window.Post(() =>
            {
                _bitmap?.Dispose();
                _bitmap = null;
            });
        }
        catch (Exception exception)
        {
            OverlayLog.Write("radial menu: could not schedule paint cleanup", exception);
        }

        _window.Dispose();
    }
}

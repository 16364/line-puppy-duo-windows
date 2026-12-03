using System.Diagnostics;
using LinePuppyDuo.Core.Interaction;
using LinePuppyDuo.Platform.Diagnostics;
using LinePuppyDuo.Platform.Windows;
using LinePuppyDuo.Rendering;
using SkiaSharp;

namespace LinePuppyDuo.App;

/// <summary>
/// Where the pet is, as far as the bubble is concerned.
/// </summary>
/// <param name="X">Left edge of the pet window, in physical screen pixels.</param>
/// <param name="Y">Top edge of the pet window, in physical screen pixels.</param>
/// <param name="Size">Edge length of the square pet window, in physical pixels.</param>
public readonly record struct PetAnchor(int X, int Y, int Size);

/// <summary>
/// The speech bubble: a second layered window that follows the pet and types
/// its text out one step at a time.
/// </summary>
/// <remarks>
/// <para>
/// This is the Windows counterpart of the bubble half of <c>PetOverlayService</c>
/// plus <c>SpeechBubbleView</c>. The Kotlin service is an Android
/// <c>Service</c> driving a <c>WindowManager</c> view; here the bubble is its
/// own <see cref="OverlayWindow"/>, so it inherits the same advantages as the
/// pet window: it never takes focus, it lets clicks through its transparent
/// margin, and it keeps animating while the WPF UI thread is busy.
/// </para>
///
/// <para><b>Threading.</b> Every piece of mutable state below belongs to the
/// bubble window's render thread. The public methods and the frame callback
/// both run there - the methods reach it through
/// <see cref="OverlayWindow.Post"/> - so no lock is needed and nothing here is
/// ever touched concurrently. Nothing here touches <c>PetAnimator</c> either,
/// so the pet's state object is never seen from two threads.</para>
///
/// <para><b>Timing</b>, ported from the Kotlin constants:</para>
/// <list type="bullet">
///   <item><description><c>26 ms</c> per typewriter step, <c>2</c> characters per step;</description></item>
///   <item><description>
///   once complete the bubble is held for <c>5000 ms</c>, then fades to alpha
///   0 over <c>180 ms</c> and the window is hidden;
///   </description></item>
///   <item><description>
///   new text that does not start with the current target text restarts the
///   typewriter; text that does continue it keeps the revealed prefix, which is
///   what makes a streaming reply look continuous.
///   </description></item>
///   <item><description>
///   following the pet is coalesced to at most one re-measure per <c>16 ms</c>
///   (<see cref="PositionThrottleMs"/>), because every re-measure re-wraps the
///   text.
///   </description></item>
/// </list>
/// </remarks>
public sealed class SpeechBubble : IDisposable
{
    /// <summary>Milliseconds between typewriter steps.</summary>
    public const int TypewriterDelayMs = 26;

    /// <summary>Characters revealed per typewriter step.</summary>
    public const int TypewriterStep = 2;

    /// <summary>How long a completed bubble stays up, in milliseconds.</summary>
    public const int HoldMs = 5000;

    /// <summary>Length of the fade-out, in milliseconds.</summary>
    public const int FadeMs = 180;

    /// <summary>
    /// Minimum interval between two repositioning passes, in milliseconds - the
    /// 16 ms throttle of the Kotlin service (<c>BUBBLE_POSITION_THROTTLE_MS</c>).
    /// </summary>
    public const int PositionThrottleMs = 16;

    // Room the window keeps around the measured bubble: one pixel on each side
    // absorbs the fraction that rounding loses, so the outline is never clipped.
    private const float WindowPadding = 1f;

    private readonly BubbleRenderer _renderer = new();
    private readonly OverlayWindow _window;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private Func<PetAnchor>? _locatePet;
    private double _dpiScale = 1.0;
    private bool _started;
    private bool _disposed;

    // ---- Render-thread state ---------------------------------------------

    private SKBitmap? _bitmap;
    private SKPaint? _textPaint;

    private string _targetText = string.Empty;
    private int _displayedCount;
    private bool _streaming;

    private long _nextTypewriterMs;
    private long _holdUntilMs = -1L;
    private long _fadeStartMs = -1L;
    private long _nextFollowMs;
    private int _alpha = 255;

    private bool _visible;
    private PetAnchor _anchor;
    private bool _layoutDirty = true;

    private BubbleLayoutResult? _layout;
    private float _tailCenterX;
    private bool _tailAtTop;
    private IReadOnlyList<BubbleTextLine> _lines = Array.Empty<BubbleTextLine>();
    private BubblePadding _padding;

    // Pending window commands. The overlay's own MoveTo/Resize/SetVisible only
    // enqueue, and enqueueing from inside the render thread would defer them to
    // the next tick; remembering the wanted values instead lets the frame
    // callback apply them itself, before it draws.
    private int _windowX = int.MinValue;
    private int _windowY = int.MinValue;
    private int _windowWidth;
    private int _windowHeight;
    private bool? _windowVisible;

    /// <summary>Creates the bubble. The window itself appears on <see cref="Start"/>.</summary>
    public SpeechBubble() => _window = new OverlayWindow("LinePuppyDuoBubble", 1, 1);

    /// <summary>
    /// True while the bubble window is on screen. Written on the render thread,
    /// so treat it as a hint only.
    /// </summary>
    public bool IsVisible => _visible;

    /// <summary>
    /// Creates the window and starts its render thread.
    /// </summary>
    /// <param name="locatePet">
    /// Invoked on the render thread to find the pet. It must be cheap and must
    /// not touch the animator - see <see cref="DesktopPet"/>'s cached anchor.
    /// </param>
    /// <param name="dpiScale">The dpi scale factor; <c>1.0</c> means "1dp == 1px".</param>
    public void Start(Func<PetAnchor> locatePet, double dpiScale)
    {
        ArgumentNullException.ThrowIfNull(locatePet);

        if (_started)
        {
            throw new InvalidOperationException("The bubble has already been started.");
        }

        _started = true;
        _locatePet = locatePet;
        _dpiScale = dpiScale <= 0 ? 1.0 : dpiScale;
        _textPaint = BubbleRenderer.CreateTextPaint((float)(BubbleStyle.FontSizeDp * _dpiScale));
        _window.Start(OnFrame);
    }

    /// <summary>
    /// Shows <paramref name="text"/>, typed out.
    /// </summary>
    /// <remarks>
    /// The Kotlin <c>showText</c> rules are kept verbatim: when the new text does
    /// not start with the current target text the typewriter restarts from the
    /// beginning; when it does, the revealed prefix is kept, which is what makes
    /// a streaming reply look continuous.
    /// </remarks>
    /// <param name="text">The full text to display.</param>
    /// <param name="streaming">
    /// <c>true</c> while more text is still expected: the cursor is drawn and
    /// the 5s hold does not start until <see cref="FinishStreaming"/> or a
    /// non-streaming <see cref="Show"/>.
    /// </param>
    public void Show(string text, bool streaming = false)
    {
        if (_disposed || !_started)
        {
            return;
        }

        var copy = text ?? string.Empty;
        _window.Post(() => ApplyShow(copy, streaming));
    }

    /// <summary>Marks the current text as complete, which starts the hold timer.</summary>
    public void FinishStreaming()
    {
        if (_disposed || !_started)
        {
            return;
        }

        _window.Post(() =>
        {
            if (!_visible)
            {
                return;
            }

            _streaming = false;
            if (_displayedCount >= _targetText.Length)
            {
                ArmHold();
            }

            _layoutDirty = true;
        });
    }

    /// <summary>
    /// Hides the bubble. <paramref name="animate"/> fades it out first, the way
    /// the Kotlin <c>hideBubble(animate = true)</c> does.
    /// </summary>
    /// <param name="animate">Whether to fade out before the window disappears.</param>
    public void Hide(bool animate = true)
    {
        if (_disposed || !_started)
        {
            return;
        }

        _window.Post(() =>
        {
            if (!_visible)
            {
                return;
            }

            if (animate && _fadeStartMs < 0L)
            {
                _holdUntilMs = -1L;
                _fadeStartMs = _clock.ElapsedMilliseconds;
            }
            else
            {
                HideNow();
            }
        });
    }

    /// <summary>
    /// Tells the bubble where the pet now is. Safe to call from any thread; the
    /// frame callback picks the value up and throttles the re-measure itself.
    /// </summary>
    /// <param name="anchor">The pet's position and size, in physical pixels.</param>
    public void Follow(PetAnchor anchor) => _anchor = anchor;

    // ---- Render thread: requests -----------------------------------------

    private void ApplyShow(string text, bool streaming)
    {
        // A new show always cancels a fade in progress, otherwise the fade timer
        // would hide the window again a few frames later.
        _fadeStartMs = -1L;
        _alpha = 255;

        if (!_visible)
        {
            _visible = true;

            if (_anchor.Size <= 0)
            {
                _anchor = _locatePet?.Invoke() ?? default;
            }

            _windowVisible = true;
        }

        // The Kotlin view compares against the *target* text and restarts the
        // reveal only when the new text does not continue the old one.
        if (!text.StartsWith(_targetText, StringComparison.Ordinal))
        {
            _displayedCount = 0;
        }

        _targetText = text;
        if (_displayedCount > _targetText.Length)
        {
            _displayedCount = _targetText.Length;
        }

        _streaming = streaming;
        _holdUntilMs = -1L;

        if (_displayedCount < _targetText.Length)
        {
            // Reveal the first step right away so a short phrase does not look
            // like it lags behind the click that asked for it.
            _nextTypewriterMs = _clock.ElapsedMilliseconds;
        }
        else if (!streaming)
        {
            ArmHold();
        }

        _layoutDirty = true;
        RebuildLayout();
    }

    private void ArmHold()
    {
        if (_holdUntilMs < 0L)
        {
            _holdUntilMs = _clock.ElapsedMilliseconds + HoldMs;
        }
    }

    private void HideNow()
    {
        _fadeStartMs = -1L;
        _holdUntilMs = -1L;
        _visible = false;
        _targetText = string.Empty;
        _displayedCount = 0;
        _streaming = false;
        _lines = Array.Empty<BubbleTextLine>();
        _layout = null;
        _layoutDirty = true;
        _alpha = 255;

        _windowVisible = false;
        _windowWidth = 1;
        _windowHeight = 1;
        _bitmap?.Dispose();
        _bitmap = null;
    }

    // ---- Render thread: frame --------------------------------------------

    private void OnFrame(IntPtr pixels, int stride)
    {
        var nowMs = _clock.ElapsedMilliseconds;

        if (_visible)
        {
            TickTypewriter(nowMs);
            TickFade(nowMs);
        }

        if (!_visible)
        {
            ClearBuffer(pixels, stride);
            ApplyWindowCommands();
            return;
        }

        TickFollow(nowMs);

        if (_layoutDirty)
        {
            RebuildLayout();
        }

        Paint(pixels, stride);
        ApplyWindowCommands();
    }

    private void TickTypewriter(long nowMs)
    {
        if (_displayedCount >= _targetText.Length || nowMs < _nextTypewriterMs)
        {
            return;
        }

        _displayedCount = Math.Min(_displayedCount + TypewriterStep, _targetText.Length);
        _nextTypewriterMs = nowMs + TypewriterDelayMs;
        _layoutDirty = true;

        if (_displayedCount >= _targetText.Length && !_streaming)
        {
            ArmHold();
        }
    }

    private void TickFollow(long nowMs)
    {
        if (nowMs < _nextFollowMs)
        {
            return;
        }

        _nextFollowMs = nowMs + PositionThrottleMs;

        // A pet that is being dragged must not leave its bubble behind. The
        // anchor is read on this thread from a field its owner updates, so this
        // never blocks and never touches the animator.
        var next = _fadeStartMs >= 0L ? _anchor : (_locatePet?.Invoke() ?? _anchor);
        if (next != _anchor)
        {
            _anchor = next;
            _layoutDirty = true;
        }
    }

    private void TickFade(long nowMs)
    {
        if (_fadeStartMs >= 0L)
        {
            var elapsed = nowMs - _fadeStartMs;
            if (elapsed >= FadeMs)
            {
                HideNow();
                return;
            }

            _alpha = (int)Math.Round(255.0 * (1.0 - (elapsed / (double)FadeMs)));
            return;
        }

        if (_holdUntilMs >= 0L && nowMs >= _holdUntilMs)
        {
            _holdUntilMs = -1L;
            _fadeStartMs = nowMs;
            _alpha = 255;
        }
    }

    // ---- Render thread: layout -------------------------------------------

    /// <summary>
    /// Re-measures the text and decides the bubble's size and screen position.
    /// Render thread only.
    /// </summary>
    private void RebuildLayout()
    {
        var paint = _textPaint;
        if (paint is null)
        {
            return;
        }

        _layoutDirty = false;

        var screen = DisplayMetrics.VirtualScreen;
        var scale = (float)_dpiScale;
        var maxWidth = BubbleLayout.ComputeMaxWidth(screen.Width, scale);
        if (maxWidth <= 4 || screen.Width <= 0 || screen.Height <= 0)
        {
            return;
        }

        var anchor = _anchor;
        if (anchor.Size <= 0)
        {
            anchor = new PetAnchor(screen.Left, screen.Top, 1);
        }

        // The text actually on screen: the revealed prefix plus the cursor while
        // streaming - the Kotlin `render()`.
        var revealed = _displayedCount <= _targetText.Length
            ? _targetText[.._displayedCount]
            : _targetText;
        var shown = _streaming ? revealed + BubbleStyle.Cursor : revealed;
        if (shown.Length == 0)
        {
            shown = " ";
        }

        // The tail side picks the padding, and the side depends on the height,
        // which depends on the padding. Settle it in a couple of passes: measure,
        // let BubbleLayout choose the side, re-measure with that side's padding.
        var strokeWidth = BubbleLayout.StrokeWidthDp * scale;
        var tailAtTop = _tailAtTop;
        IReadOnlyList<string> lines = Array.Empty<string>();
        var padding = BubbleLayout.ComputeTailPadding(tailAtTop, scale);
        var bubbleWidth = 1;
        var bubbleHeight = 1;
        BubbleLayoutResult placed = default!;

        for (var pass = 0; pass < 3; pass++)
        {
            padding = BubbleLayout.ComputeTailPadding(tailAtTop, scale);
            var textWidth = Math.Max(
                1,
                maxWidth - padding.Left - padding.Right - (int)Math.Ceiling(strokeWidth * 2));
            lines = BubbleRenderer.WrapLines(shown, paint, textWidth);
            var (textWidthPx, textHeightPx) = BubbleRenderer.MeasureText(lines, paint, textWidth);

            bubbleWidth = Math.Max(
                1,
                (int)Math.Ceiling(textWidthPx + padding.Left + padding.Right + (strokeWidth * 2) + WindowPadding));
            bubbleHeight = Math.Max(
                1,
                (int)Math.Ceiling(textHeightPx + padding.Top + padding.Bottom + (strokeWidth * 2) + WindowPadding));

            // A long streaming answer can grow the bubble without any bound.
            // The window would then ask Win32 for a DIB that is taller than the
            // screen - and on a machine that cannot allocate it the window
            // would be left without a pixel buffer, which is the crash this
            // clamp avoids. The bubble never grows past the screen anyway.
            bubbleWidth = Math.Min(bubbleWidth, Math.Max(1, screen.Width));
            bubbleHeight = Math.Min(bubbleHeight, Math.Max(1, screen.Height));

            placed = BubbleLayout.Compute(
                screenWidth: screen.Width,
                screenHeight: screen.Height,
                petX: anchor.X - screen.Left,
                petY: anchor.Y - screen.Top,
                petWidth: anchor.Size,
                bubbleWidth: bubbleWidth,
                bubbleHeight: bubbleHeight,
                statusBarTop: 0,
                navBarHeight: 0,
                scale: scale);

            if (placed.TailAtTop == tailAtTop)
            {
                break;
            }

            tailAtTop = placed.TailAtTop;
        }

        // The tail must not run past the rounded corners of the body - the same
        // coerceIn the Kotlin drawable applies.
        var corner = BubbleLayout.CornerRadiusDp * scale;
        var tailCenterX = Math.Clamp(
            placed.TailCenterX,
            corner + (strokeWidth / 2f),
            Math.Max(corner + (strokeWidth / 2f), bubbleWidth - corner - (strokeWidth / 2f)));

        _tailAtTop = tailAtTop;
        _padding = padding;
        _tailCenterX = tailCenterX;
        _lines = BubbleRenderer.LayoutLines(
            lines,
            paint,
            blockHeight: bubbleHeight - padding.Top - padding.Bottom,
            topInset: padding.Top);
        _layout = placed;

        EnsureBitmap(bubbleWidth, bubbleHeight);

        _windowX = screen.Left + (int)Math.Round(placed.X);
        _windowY = screen.Top + (int)Math.Round(placed.Y);
    }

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
        _windowWidth = width;
        _windowHeight = height;
    }

    /// <summary>
    /// Applies the queued window changes. Called at the very end of a frame, so
    /// the buffer has already been filled for the new size.
    /// </summary>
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

    // ---- Render thread: painting -----------------------------------------

    private void Paint(IntPtr pixels, int stride)
    {
        var bitmap = _bitmap;
        var paint = _textPaint;
        var layout = _layout;
        if (bitmap is null || paint is null || layout is null)
        {
            ClearBuffer(pixels, stride);
            return;
        }

        var width = bitmap.Width;
        var height = bitmap.Height;

        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);

            // The fade is a save-layer alpha so the whole bubble - paper, ink and
            // tail - fades as one picture. Fading each paint separately would let
            // the body show through the tail while the alpha drops.
            using (var fadePaint = new SKPaint
            {
                Color = new SKColor(255, 255, 255, (byte)Math.Clamp(_alpha, 0, 255)),
                IsAntialias = true,
            })
            {
                canvas.SaveLayer(new SKRect(0, 0, width, height), fadePaint);
            }

            _renderer.DrawBubble(canvas, width, height, _tailAtTop, _tailCenterX, (float)_dpiScale);

            var centerX = (_padding.Left + (width - _padding.Right)) / 2f;
            BubbleRenderer.DrawText(canvas, _lines, paint, centerX);
            canvas.Restore();
        }

        unsafe
        {
            // Copy at most what the window's buffer can hold. The window is
            // resized through Post(), so for the frames between "bubble shown"
            // and "resize applied" the buffer can be smaller than the bitmap;
            // copying the bitmap size there would write off the end of the DIB.
            PixelBufferWriter.Copy(bitmap, pixels, stride, _window.PixelHeight);
        }
    }

    /// <summary>
    /// Clears the overlay's pixel buffer.
    /// </summary>
    /// <remarks>
    /// The size must come from the <em>window</em>, not from the Skia bitmap: the
    /// bubble drops its bitmap when it hides, and the layered window is 1x1 until
    /// the next show. Writing the bitmap's size through the window's stride would
    /// run off the end of the buffer.
    /// </remarks>
    private void ClearBuffer(IntPtr pixels, int stride) =>
        PixelBufferWriter.Clear(pixels, stride, _window.PixelHeight);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // The Skia objects belong to the render thread, so release them there
        // before the window tears that thread down.
        try
        {
            _window.Post(() =>
            {
                _bitmap?.Dispose();
                _bitmap = null;
                _textPaint?.Dispose();
                _textPaint = null;
            });
        }
        catch (Exception exception)
        {
            OverlayLog.Write("bubble: could not schedule paint cleanup", exception);
        }

        _window.Dispose();
    }
}

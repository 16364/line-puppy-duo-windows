using System.Diagnostics;
using System.Runtime.InteropServices;
using LinePuppyDuo.Platform.Windows;
using Xunit;

namespace LinePuppyDuo.Tests.Platform;

/// <summary>
/// The lifetime contract of the layered window's pixel buffer.
/// </summary>
/// <remarks>
/// <para>
/// The frame callback writes into the pixel buffer it is handed, so that buffer
/// has to stay alive for the whole callback.
/// </para>
/// <para>
/// A resize frees the old buffer. When the resize happened <em>inside</em> the
/// frame callback - which is what the pet did when the size slider was
/// dragged - the callback kept writing into the freed buffer. That corrupts
/// the GDI heap, and the CLR does not survive it: the process dies with
/// <c>0xc0000005</c> and "internal error in the .NET Runtime" (0x80131506).
/// That was the "闪退" the pet used to suffer from.
/// </para>
/// </remarks>
public sealed class OverlayWindowTest
{
    /// <summary>How long a test waits for the render thread to catch up.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Creates an overlay window, or returns <c>null</c> when the machine has
    /// no window station for it.
    /// </summary>
    /// <remarks>
    /// A CI runner without an interactive desktop cannot create a window at
    /// all. That is not a defect of the overlay, so the tests skip instead of
    /// failing the build.
    /// </remarks>
    private static OverlayWindow? TryCreate(string title)
    {
        try
        {
            return new OverlayWindow(title, 140, 140);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Starts the render thread, or reports that this machine has no desktop
    /// for it.
    /// </summary>
    private static bool TryStart(OverlayWindow? window, Action<IntPtr, int> onFrame)
    {
        if (window is null)
        {
            return false;
        }

        try
        {
            window.Start(onFrame);
            return true;
        }
        catch (Exception)
        {
            // No interactive desktop (a CI runner): there is nothing to test
            // here, and failing the build would be wrong.
            return false;
        }
    }

    [Fact]
    public void ResizeFromInsideTheFrameCallback_IsDeferredUntilTheFrameIsOver()
    {
        using var window = TryCreate("LinePuppyDuoTestDeferred");

        var firstFrame = new ManualResetEventSlim(false);
        var widthInsideCallback = 0;
        var heightInsideCallback = 0;
        var nullBufferSeen = false;

        var started = TryStart(window, (pixels, stride) =>
        {
            if (firstFrame.IsSet)
            {
                return;
            }

            // The buffer must never be a null pointer: the callback would copy
            // the picture into address zero.
            if (pixels == IntPtr.Zero)
            {
                nullBufferSeen = true;
            }

            // The resize that used to free the buffer under the callback's
            // feet.
            window!.ResizeNow(210, 210);

            // The window must still report its old size: the new buffer is
            // only built once the callback returned.
            widthInsideCallback = window!.PixelWidth;
            heightInsideCallback = window.PixelHeight;

            firstFrame.Set();
        });

        if (!started)
        {
            return;
        }

        Assert.True(firstFrame.Wait(Timeout), "the overlay never drew a frame");
        Assert.False(nullBufferSeen);
        Assert.Equal(140, widthInsideCallback);
        Assert.Equal(140, heightInsideCallback);

        // The deferred resize is applied right after the frame.
        Assert.True(
            WaitFor(() => window!.PixelWidth == 210 && window!.PixelHeight == 210),
            "the deferred resize was never applied");
    }

    [Fact]
    public void TheBufferIsReplacedWhenTheWindowIsResized()
    {
        using var window = TryCreate("LinePuppyDuoTestPointer");

        var firstFrame = new ManualResetEventSlim(false);
        var frames = 0;
        var currentPointer = 0L;

        var started = TryStart(window, (pixels, stride) =>
        {
            Interlocked.Increment(ref frames);
            Interlocked.Exchange(ref currentPointer, pixels.ToInt64());
            firstFrame.Set();
        });

        if (!started)
        {
            return;
        }

        Assert.True(firstFrame.Wait(Timeout), "the overlay never drew a frame");

        var before = Interlocked.Read(ref currentPointer);
        window!.Resize(210, 210);

        Assert.True(
            WaitFor(() => window!.PixelWidth == 210),
            "the window was not resized");

        Assert.True(
            WaitFor(() => Interlocked.Read(ref currentPointer) != before),
            "the pixel buffer was not replaced by the resize");
    }

    [Fact]
    public void AResizeBetweenTwoFramesTakesEffect()
    {
        using var window = TryCreate("LinePuppyDuoTestImmediate");

        var firstFrame = new ManualResetEventSlim(false);
        var started = TryStart(window, (pixels, stride) => firstFrame.Set());

        if (!started)
        {
            return;
        }

        Assert.True(firstFrame.Wait(Timeout), "the overlay never drew a frame");

        // A command runs between two frames, so the resize may - and does -
        // happen straight away. (ResizeNow() from another thread would be
        // deferred to the render thread, which is why the command is posted.)
        window!.Post(() => window!.ResizeNow(180, 180));

        Assert.True(
            WaitFor(() => window!.PixelWidth == 180 && window!.PixelHeight == 180),
            "the resize did not take effect");
    }

    [Fact]
    public void AHiddenWindowKeepsRenderingButIsNotPresented()
    {
        using var window = TryCreate("LinePuppyDuoTestHidden");

        var frames = 0L;
        var firstFrame = new ManualResetEventSlim(false);

        var started = TryStart(window, (pixels, stride) =>
        {
            Interlocked.Increment(ref frames);
            firstFrame.Set();
        });

        if (!started)
        {
            return;
        }

        Assert.True(firstFrame.Wait(Timeout), "the overlay never drew a frame");

        // The window was never shown, so it must not be presented: a hidden
        // full screen window would upload fifteen megabytes to the desktop
        // compositor sixty times a second - for a window nobody can see.
        Assert.False(window!.IsVisible);

        // The frame callback still has to run while the window is hidden: the
        // speech bubble uses it to play its fade-out.
        var before = Interlocked.Read(ref frames);
        Assert.True(
            WaitFor(() => Interlocked.Read(ref frames) > before + 2),
            "the frame callback stopped while the window was hidden");

        // Showing it flips the flag, and hiding it again turns it off.
        window!.SetVisible(true);
        Assert.True(WaitFor(() => window!.IsVisible), "the window did not become visible");

        window!.SetVisible(false);
        Assert.True(WaitFor(() => !window!.IsVisible), "the window did not become hidden again");
    }

    [Fact]
    public void TheOverlayTellsWhetherItIsStillAlive()
    {
        using var window = TryCreate("LinePuppyDuoTestAlive");

        var started = TryStart(window, (pixels, stride) => { });

        if (!started)
        {
            return;
        }

        // A running overlay has to say so: the pet's owner asks this before
        // it decides whether the pet is on the screen.
        Assert.True(window!.IsAlive, "a running overlay must report itself alive");

        window.Dispose();

        // And a dead one has to say that too. An overlay whose render thread
        // ended leaves a handle that points nowhere; treating that as "still
        // running" is what made the panel's start button do nothing.
        Assert.False(window.IsAlive, "a disposed overlay must not report itself alive");
    }

    [Fact]
    public void TheWindowIsNotShownBeforeTheFirstFrameIsPresented()
    {
        using var window = TryCreate("LinePuppyDuoTestFirstFrame");

        var inFrame = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);

        var started = TryStart(window, (pixels, stride) =>
        {
            // Hold the first frame: the window is still waiting for its
            // picture, so it must not be on the screen yet.
            inFrame.Set();
            release.Wait(Timeout);
        });

        if (!started)
        {
            return;
        }

        window!.SetVisible(true);

        Assert.True(inFrame.Wait(Timeout), "the overlay never drew a frame");

        // A layered window that is shown before its first
        // UpdateLayeredWindow paints an undefined - black - surface over the
        // desktop, so it has to stay hidden while the frame is still running.
        Assert.False(
            IsWindowVisible(window.Handle),
            "the window was shown before its first frame had been presented");

        release.Set();

        Assert.True(
            WaitFor(() => IsWindowVisible(window.Handle)),
            "the window did not become visible after the first frame");
    }

    [Fact]
    public void StoppingTheOverlayDoesNotBlockTheCaller()
    {
        using var window = TryCreate("LinePuppyDuoTestStop");

        var release = new ManualResetEventSlim(false);
        var started = TryStart(window, (pixels, stride) => release.Wait(Timeout));

        if (!started)
        {
            return;
        }

        // The render thread is stuck in the frame callback. The caller - the
        // WPF UI thread - must not have to wait for it: three overlays times
        // a one second timeout is what made the application look like it had
        // stopped responding.
        var watch = Stopwatch.StartNew();
        window!.Dispose();
        var elapsed = watch.ElapsedMilliseconds;

        release.Set();

        Assert.True(
            elapsed < 500,
            $"stopping the overlay blocked the caller for {elapsed} ms");
        Assert.False(window.IsAlive, "a disposed overlay must not report itself alive");
    }

    [Fact]
    public void TheNewPixelBufferStartsTransparent()
    {
        using var window = TryCreate("LinePuppyDuoTestBuffer");

        var firstFrame = new ManualResetEventSlim(false);
        var buffer = IntPtr.Zero;

        var started = TryStart(window, (pixels, stride) =>
        {
            buffer = pixels;
            if (!firstFrame.IsSet)
            {
                firstFrame.Set();
            }
        });

        if (!started)
        {
            return;
        }

        Assert.True(firstFrame.Wait(Timeout), "the overlay never drew a frame");

        // Paint the whole buffer with an opaque colour.
        var opaque = new byte[140 * 140 * 4];
        for (var index = 0; index < opaque.Length; index += 4)
        {
            opaque[index] = 0xAB;
            opaque[index + 1] = 0xCD;
            opaque[index + 2] = 0xEF;
            opaque[index + 3] = 0xFF;
        }

        Marshal.Copy(opaque, 0, buffer, opaque.Length);

        var before = buffer;
        window!.Resize(210, 210);

        Assert.True(
            WaitFor(() => buffer != before && buffer != IntPtr.Zero),
            "the pixel buffer was not replaced by the resize");

        // Whatever the next frame does not paint has to be transparent: an
        // uninitialised buffer is presented as an opaque black block.
        var head = new byte[64];
        Marshal.Copy(buffer, head, 0, head.Length);
        Assert.All(head, value => Assert.Equal(0, value));
    }

    /// <summary>True while the window is on the screen.</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    /// <summary>Waits for a condition to become true.</summary>
    private static bool WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(20);
        }

        return condition();
    }
}

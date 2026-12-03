using LinePuppyDuo.Platform.Windows;

namespace LinePuppyDuo.Platform.Windows;

/// <summary>An integer rectangle in physical screen pixels.</summary>
/// <param name="Left">Left edge.</param>
/// <param name="Top">Top edge.</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;

    public int Bottom => Top + Height;

    public int CenterX => Left + (Width / 2);

    public int CenterY => Top + (Height / 2);
}

/// <summary>
/// Screen metrics the overlay needs: the virtual desktop across all monitors
/// and the system DPI.
/// </summary>
/// <remarks>
/// The Android original clamps the pet to the screen bounds; on Windows the
/// desktop can span several monitors, so the bounds are the virtual screen.
/// </remarks>
public static class DisplayMetrics
{
    /// <summary>
    /// Scale factor of the primary display (1.0 = 96 DPI = 100%).
    /// </summary>
    public static double PrimaryDpiScale
    {
        get
        {
            var dpi = NativeMethods.GetDpiForWindow(IntPtr.Zero);
            return dpi == 0 ? 1.0 : dpi / 96.0;
        }
    }

    /// <summary>The bounding box of all connected monitors, in physical pixels.</summary>
    public static PixelRect VirtualScreen => new(
        NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

    /// <summary>The primary monitor, in physical pixels.</summary>
    public static PixelRect PrimaryScreen => new(
        0,
        0,
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN));
}

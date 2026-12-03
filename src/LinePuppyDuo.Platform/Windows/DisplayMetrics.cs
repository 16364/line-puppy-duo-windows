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
    /// <remarks>
    /// The window handle of the system ("desktop") is of no use here:
    /// <c>GetDpiForWindow</c> needs a real window and answers 0 for an invalid
    /// one, so the pet used to be drawn at 140 physical pixels on every
    /// display - half the size on a 200% one. The system DPI is the right
    /// source for the size the pet starts with.
    /// </remarks>
    public static double PrimaryDpiScale
    {
        get
        {
            var dpi = NativeMethods.GetDpiForSystem();
            if (dpi == 0)
            {
                return 1.0;
            }

            // Clamped: a broken font/dpi configuration must not blow the pet
            // up to a size the graphics memory cannot hold.
            return Math.Clamp(dpi / 96.0, 1.0, 3.0);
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

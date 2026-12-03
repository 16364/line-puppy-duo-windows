using System.Runtime.InteropServices;

namespace LinePuppyDuo.Platform.Windows;

/// <summary>
/// How long the user has been away from the keyboard and the mouse.
/// </summary>
/// <remarks>
/// The Android original counts how long the screen has been on and nudges the
/// user after 45 minutes ("you have been staring at this for a while"). That
/// is a proxy for "the user is still there", but on a desktop the real
/// question is whether the user is interacting, so
/// <c>GetLastInputInfo</c> is both simpler and more accurate than tracking
/// display power.
/// </remarks>
public static class IdleTime
{
    /// <summary>
    /// The time since the last keyboard or mouse input.
    /// </summary>
    public static TimeSpan SinceLastInput
    {
        get
        {
            var info = new LASTINPUTINFO
            {
                cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>(),
            };

            if (!GetLastInputInfo(ref info))
            {
                return TimeSpan.Zero;
            }

            var elapsed = unchecked((uint)Environment.TickCount - info.dwTime);
            return TimeSpan.FromMilliseconds(elapsed);
        }
    }

    /// <summary>True when the user has not touched the machine for a while.</summary>
    /// <param name="threshold">The idle threshold.</param>
    public static bool IsIdleFor(TimeSpan threshold) => SinceLastInput >= threshold;

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
}

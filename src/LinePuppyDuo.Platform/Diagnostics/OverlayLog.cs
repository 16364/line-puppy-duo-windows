using System.Diagnostics;
using System.Text;

namespace LinePuppyDuo.Platform.Diagnostics;

/// <summary>
/// File logging for the native overlay layer.
/// </summary>
/// <remarks>
/// <para>The overlay runs on its own thread where an unhandled exception would
/// be invisible to the user, and the application-level crash handler does not
/// see it either. Everything interesting is therefore written to a log file.</para>
/// <para>The log is written <em>always</em>, not only in a debug build: the
/// alternative was a pet that silently stops animating with no clue why. It is
/// a few kilobytes per session and lives in the temp folder.</para>
/// </remarks>
public static class OverlayLog
{
    private static readonly object Gate = new();
    private static readonly string? FilePath = ResolvePath();

    /// <summary>True when logging is enabled.</summary>
    public static bool Enabled => FilePath is not null;

    /// <summary>Writes one line to the log file. Never throws.</summary>
    public static void Write(string message)
    {
        if (FilePath is null)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                var line = new StringBuilder()
                    .Append(DateTime.Now.ToString("HH:mm:ss.fff"))
                    .Append(" [overlay] ")
                    .AppendLine(message)
                    .ToString();
                File.AppendAllText(FilePath, line);
            }
        }
        catch
        {
            // Logging must never break the overlay.
        }
    }

    /// <summary>Writes an exception with its stack trace.</summary>
    public static void Write(string message, Exception exception)
    {
        Write($"{message}: {exception}");
    }

    private static string? ResolvePath()
    {
        try
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "line-puppy-duo");
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, "overlay.log");
        }
        catch
        {
            // Without a log file the overlay still works, it just gets quiet.
            return null;
        }
    }

    /// <summary>Logs a message only when debugging is enabled.</summary>
    public static void Debug(string message)
    {
        if (Enabled)
        {
            Write(message);
        }
    }
}

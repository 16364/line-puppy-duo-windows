// Watches the pet's windows for "not responding" the way Windows does: it
// sends a WM_NULL and waits. A window that does not answer within the
// timeout is reported as hung - exactly what the user sees as 未响应.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class Program
{
    private const uint WM_NULL = 0x0000;
    private const uint SMTO_ABORTIFHUNG = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam,
        uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private static int Main(string[] args)
    {
        var processName = args.Length > 0 ? args[0] : "LinePuppyDuo";
        var seconds = args.Length > 1 && int.TryParse(args[1], out var parsed) ? parsed : 180;

        var processes = Process.GetProcessesByName(processName);
        if (processes.Length == 0)
        {
            Console.WriteLine($"[probe] no process named {processName}");
            return 1;
        }

        var pid = (uint)processes[0].Id;
        Console.WriteLine($"[probe] watching {processName} (pid {pid}) for {seconds}s");

        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        var worst = 0L;
        var hangs = 0;
        var samples = 0;

        while (DateTime.UtcNow < deadline)
        {
            foreach (var hwnd in TopLevelWindows(pid))
            {
                var title = Title(hwnd);
                var visible = IsWindowVisible(hwnd);
                var watch = Stopwatch.StartNew();
                var ok = SendMessageTimeout(hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero,
                    SMTO_ABORTIFHUNG, 3000u, out _);
                watch.Stop();

                samples++;
                var ms = watch.ElapsedMilliseconds;
                if (ms > worst)
                {
                    worst = ms;
                }

                if (ok == IntPtr.Zero)
                {
                    hangs++;
                    Console.WriteLine($"[probe] !! HUNG: '{title}' (visible={visible}) did not answer in 3000 ms");
                }
                else if (ms > 500)
                {
                    Console.WriteLine($"[probe] slow: '{title}' (visible={visible}) took {ms} ms");
                }
            }

            Thread.Sleep(1000);
        }

        Console.WriteLine($"[probe] done: {samples} probes, {hangs} hangs, worst round trip {worst} ms");
        return hangs == 0 ? 0 : 2;
    }

    private static List<IntPtr> TopLevelWindows(uint pid)
    {
        var found = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var owner);
            if (owner == pid)
            {
                found.Add(hwnd);
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    private static string Title(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        GetWindowTextW(hwnd, buffer, buffer.Capacity);
        var className = new StringBuilder(256);
        GetClassNameW(hwnd, className, className.Capacity);
        return $"{buffer} [{className}]";
    }
}

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using LinePuppyDuo.Platform.Diagnostics;
using LinePuppyDuo.Platform.Windows;
using LinePuppyDuo.Rendering;
using SkiaSharp;

namespace LinePuppyDuo.App;

/// <summary>
/// The notification area icon: the app's real home on Windows.
/// </summary>
/// <remarks>
/// <para>
/// The Android original has no system tray, but the Windows port needs one:
/// the control panel window may be closed at any time, and the pet must keep
/// running in the background. The tray icon is therefore the only permanent
/// handle the user has on the application.
/// </para>
/// <para>
/// The implementation is a hand written Win32 <c>Shell_NotifyIcon</c> client
/// instead of <c>System.Windows.Forms.NotifyIcon</c>, because the project
/// deliberately does not pull in the Windows Forms stack (it would drag
/// <c>UseWindowsForms</c> and a second XAML/WindowsForms interop layer into a
/// WPF app). Everything the tray needs - the icon, the context menu, the
/// balloon - is reachable through <c>user32.dll</c> and <c>shell32.dll</c>
/// alone, and the artwork is converted with SkiaSharp, which the renderer
/// already uses.
/// </para>
/// <para>
/// The hidden message window is a WPF <see cref="HwndSource"/> bound to
/// <c>HWND_MESSAGE</c>: it lives on the UI thread, so it inherits the WPF
/// dispatcher, and it never takes focus or steals space on screen.
/// </para>
/// </remarks>
public sealed class PetTrayIcon : IDisposable
{
    /// <summary>The identifier of the notification icon.</summary>
    public const uint IconId = 0x4C50;

    /// <summary>Side length of the generated icon, in pixels.</summary>
    private const int IconSize = 32;

    private const int WmNull = 0x0000;
    private const int WmContextMenu = 0x007B;
    private const int WmMouseMove = 0x0200;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonDown = 0x0204;
    private const int WmRButtonUp = 0x0205;
    private const int WmApp = 0x8000;

    /// <summary>The callback message the shell may use.</summary>
    private const int WmCallback = WmApp + 1;

    /// <summary>
    /// The id of the custom message a second instance sends to bring this
    /// instance's control panel to the front.
    /// </summary>
    /// <remarks>
    /// <c>RegisterWindowMessage</c> returns the same id in every process for
    /// the same name, so both sides agree without sharing a constant.
    /// </remarks>
    private static readonly int ShowPanelMessageId =
        RegisterWindowMessage("LinePuppyDuo.ShowPanel");

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegisterWindowMessage(string lpString);

    // ---- Shell_NotifyIcon -------------------------------------------------
    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;
    private const uint NimSetVersion = 0x00000004;

    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint NifInfo = 0x00000010;

    private const uint NotifyIconVersion4 = 4;
    private const uint NiifInfo = 0x00000001;

    // ---- Menu -------------------------------------------------------------
    private const uint MfString = 0x00000000;
    private const uint MfGrayed = 0x00000001;
    private const uint MfUnchecked = 0x00000000;
    private const uint MfChecked = 0x00000008;
    private const uint MfSeparator = 0x00000800;

    private const uint TpmLeftAlign = 0x0000;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmNonotify = 0x0080;
    private const uint TpmReturnCmd = 0x0100;

    // ---- Icons ------------------------------------------------------------
    private const uint ImageIcon = 1;
    private const uint LrLoadFromFile = 0x00000010;
    private const uint IconResourceVersion = 0x00030000;

    private const int CmdShowPanel = 1001;
    private const int CmdStartPet = 1002;
    private const int CmdStopPet = 1003;
    private const int CmdAutoStart = 1004;
    private const int CmdExit = 1005;

    /// <summary><c>IDI_APPLICATION</c>.</summary>
    private static readonly IntPtr IdiApplication = new(32512);

    private readonly Func<bool>? _isPetRunning;

    private HwndSource? _source;
    private IntPtr _iconHandle;
    private bool _ownsIconHandle;
    private bool _added;
    private bool _disposed;

    /// <summary>Creates the tray icon. It does not appear until <see cref="Show"/>.</summary>
    /// <param name="isPetRunning">
    /// Tells the menu whether the pet is currently on screen, so that the
    /// "start"/"stop" entries can be greyed out. May be <c>null</c>.
    /// </param>
    public PetTrayIcon(Func<bool>? isPetRunning = null)
    {
        _isPetRunning = isPetRunning;
    }

    /// <summary>Raised when the user asks for the control panel (double click).</summary>
    public event Action? PanelToggled;

    /// <summary>Raised when the user picks "show the control panel".</summary>
    public event Action? PanelRequested;

    /// <summary>Raised when the user picks "start the pet".</summary>
    public event Action? StartPetRequested;

    /// <summary>Raised when the user picks "stop the pet".</summary>
    public event Action? StopPetRequested;

    /// <summary>Raised when the user toggles the "start with Windows" entry.</summary>
    public event Action<bool>? AutoStartChanged;

    /// <summary>Raised when the user picks "quit".</summary>
    public event Action? ExitRequested;

    /// <summary>True while the icon is registered with the shell.</summary>
    public bool IsVisible => _added;

    /// <summary>
    /// The path of the cached icon file. The PNG artwork is converted to an
    /// ICO once and kept in the application data folder, so the tray can be
    /// restored instantly on the next start.
    /// </summary>
    public static string CachePath => Path.Combine(CacheDirectory, "tray.ico");

    /// <summary>The folder that holds the cached icon.</summary>
    public static string CacheDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LinePuppyDuo");

    /// <summary>Creates the message window and registers the icon with the shell.</summary>
    public void Show()
    {
        if (_disposed || _added)
        {
            return;
        }

        try
        {
            EnsureSource();
        }
        catch (Exception exception)
        {
            OverlayLog.Write("tray: cannot create the message window", exception);
            return;
        }

        var handle = _source?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        _iconHandle = CreateIconHandle();
        if (_iconHandle == IntPtr.Zero)
        {
            // The last resort: the plain application icon.
            _iconHandle = LoadIcon(IntPtr.Zero, IdiApplication);
            _ownsIconHandle = false;
        }

        var data = new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(),
            hWnd = handle,
            uID = IconId,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = WmCallback,
            hIcon = _iconHandle,
            szTip = "线条小狗",
        };

        if (!Shell_NotifyIcon(NimAdd, ref data))
        {
            OverlayLog.Write("tray: Shell_NotifyIcon(NIM_ADD) failed");
            return;
        }

        _added = true;

        // Version 4 makes the shell send WM_CONTEXTMENU / WM_LBUTTONDBLCLK
        // directly instead of packing the mouse event into the callback
        // message, which is what the menu below expects.
        var version = new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(),
            hWnd = handle,
            uID = IconId,
            uTimeoutOrVersion = NotifyIconVersion4,
        };

        if (!Shell_NotifyIcon(NimSetVersion, ref version))
        {
            OverlayLog.Write("tray: Shell_NotifyIcon(NIM_SETVERSION) failed");
        }
    }

    /// <summary>Removes the icon from the notification area.</summary>
    public void Hide()
    {
        if (!_added)
        {
            return;
        }

        var handle = _source?.Handle ?? IntPtr.Zero;
        if (handle != IntPtr.Zero)
        {
            var data = new NotifyIconData
            {
                cbSize = Marshal.SizeOf<NotifyIconData>(),
                hWnd = handle,
                uID = IconId,
            };

            Shell_NotifyIcon(NimDelete, ref data);
        }

        _added = false;
    }

    /// <summary>Changes the tooltip of the icon.</summary>
    /// <param name="text">The new tooltip.</param>
    public void SetToolTip(string text)
    {
        var handle = _source?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var data = new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(),
            hWnd = handle,
            uID = IconId,
            uFlags = NifTip,
            szTip = text ?? string.Empty,
        };

        Shell_NotifyIcon(NimModify, ref data);
    }

    /// <summary>
    /// Shows a balloon notification above the icon. This is the Windows
    /// counterpart of the Android notification channel.
    /// </summary>
    /// <param name="title">The title of the balloon.</param>
    /// <param name="text">The body of the balloon.</param>
    /// <param name="timeoutMs">How long the balloon stays up, in milliseconds.</param>
    public void ShowBalloon(string title, string text, int timeoutMs = 8000)
    {
        var handle = _source?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var data = new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(),
            hWnd = handle,
            uID = IconId,
            uFlags = NifInfo,
            szInfoTitle = title ?? string.Empty,
            szInfo = text ?? string.Empty,
            dwInfoFlags = NiifInfo,
            uTimeoutOrVersion = (uint)Math.Max(1000, timeoutMs),
        };

        if (!Shell_NotifyIcon(NimModify, ref data))
        {
            OverlayLog.Write("tray: Shell_NotifyIcon(NIM_MODIFY/NIF_INFO) failed");
        }
    }

    // ---- Message window ---------------------------------------------------

    private void EnsureSource()
    {
        if (_source is not null)
        {
            return;
        }

        // The window has to be a TOP-LEVEL window: Shell_NotifyIcon refuses to
        // associate an icon with a child window, and it silently succeeds
        // without showing anything when the handle belongs to a
        // HWND_MESSAGE window (which is a child of the desktop's message
        // queue). That is why the tray stayed empty until this was fixed.
        var parameters = new HwndSourceParameters(SingleInstanceGuard.TrayWindowName)
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP
            Width = 1,
            Height = 1,
            PositionX = 0,
            PositionY = 0,
            HwndSourceHook = OnWindowMessage,
        };

        // The window is never shown, so it does not appear in the task bar.
        _source = new HwndSource(parameters);
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // The custom message a second instance sends to bring this instance's
        // control panel to the front.
        if (msg == ShowPanelMessageId)
        {
            handled = true;
            PanelRequested?.Invoke();
            return IntPtr.Zero;
        }

        switch (msg)
        {
            case WmContextMenu:
                handled = true;
                ShowContextMenuOnce();
                return IntPtr.Zero;

            case WmLButtonDblClk:
                handled = true;
                PanelToggled?.Invoke();
                return IntPtr.Zero;

            case WmCallback:
                handled = true;
                HandleShellEvent(wParam, lParam);
                return IntPtr.Zero;

            default:
                return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Decodes the callback message of the shell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Since version 4 of the notification icon API the shell packs the mouse
    /// event into the callback message: <c>wParam</c> holds the cursor
    /// position (x in the low word, y in the high word) and <c>lParam</c>
    /// holds the event in its low word and the icon id in its high word.
    /// Older shells use the legacy layout, where the event is in
    /// <c>wParam</c> and the position is in <c>lParam</c>; both are accepted.
    /// </para>
    /// </remarks>
    /// <param name="wParam">The message parameter.</param>
    /// <param name="lParam">The message parameter.</param>
    private void HandleShellEvent(IntPtr wParam, IntPtr lParam)
    {
        var low = lParam.ToInt64() & 0xFFFF;
        var code = (int)low;

        if (!IsMouseMessage(code))
        {
            // The legacy layout: the event code is in wParam.
            code = (int)(wParam.ToInt64() & 0xFFFF);
        }

        switch (code)
        {
            case WmContextMenu:
                ShowContextMenuOnce();
                break;

            case WmLButtonDblClk:
                PanelToggled?.Invoke();
                break;
        }
    }

    /// <summary>True when the code is one of the mouse messages of the shell.</summary>
    /// <param name="code">The event code.</param>
    private static bool IsMouseMessage(int code) => code is
        WmMouseMove or
        WmLButtonDown or
        WmLButtonUp or
        WmLButtonDblClk or
        WmRButtonDown or
        WmRButtonUp or
        WmContextMenu;

    /// <summary>
    /// Opens the context menu, but not twice in a row: the shell sends
    /// <c>WM_CONTEXTMENU</c> and some shells send the direct window message
    /// as well.
    /// </summary>
    private void ShowContextMenuOnce()
    {
        var now = Environment.TickCount64;
        if (now - _lastMenuShownMs < 500)
        {
            return;
        }

        _lastMenuShownMs = now;
        ShowContextMenu();
    }

    private long _lastMenuShownMs = long.MinValue / 4;

    // ---- Context menu -----------------------------------------------------

    private void ShowContextMenu()
    {
        var handle = _source?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var running = _isPetRunning?.Invoke() ?? false;

            AppendMenuW(menu, MfString, new UIntPtr((uint)CmdShowPanel), "显示控制面板");
            AppendMenuW(menu, MfSeparator, UIntPtr.Zero, null);
            AppendMenuW(
                menu,
                running ? MfString | MfGrayed : MfString,
                new UIntPtr((uint)CmdStartPet),
                "启动桌宠");
            AppendMenuW(
                menu,
                running ? MfString : MfString | MfGrayed,
                new UIntPtr((uint)CmdStopPet),
                "停止桌宠");
            AppendMenuW(menu, MfSeparator, UIntPtr.Zero, null);

            var autoStart = SafeIsAutoStartEnabled();
            AppendMenuW(
                menu,
                MfString | (autoStart ? MfChecked : MfUnchecked),
                new UIntPtr((uint)CmdAutoStart),
                "开机自启");
            AppendMenuW(menu, MfSeparator, UIntPtr.Zero, null);
            AppendMenuW(menu, MfString, new UIntPtr((uint)CmdExit), "退出");

            GetCursorPos(out var point);
            SetForegroundWindow(handle);

            var command = TrackPopupMenuEx(
                menu,
                TpmLeftAlign | TpmRightButton | TpmReturnCmd | TpmNonotify,
                point.X,
                point.Y,
                handle,
                IntPtr.Zero);

            // The shell only dismisses the menu properly when the window that
            // owns it becomes the foreground window again.
            PostMessage(handle, WmNull, IntPtr.Zero, IntPtr.Zero);

            DispatchCommand((int)command);
        }
        catch (Exception exception)
        {
            OverlayLog.Write("tray: the context menu failed", exception);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private void DispatchCommand(int command)
    {
        switch (command)
        {
            case CmdShowPanel:
                PanelRequested?.Invoke();
                break;

            case CmdStartPet:
                StartPetRequested?.Invoke();
                break;

            case CmdStopPet:
                StopPetRequested?.Invoke();
                break;

            case CmdAutoStart:
                AutoStartChanged?.Invoke(!SafeIsAutoStartEnabled());
                break;

            case CmdExit:
                ExitRequested?.Invoke();
                break;
        }
    }

    private static bool SafeIsAutoStartEnabled()
    {
        try
        {
            return AutoStart.IsEnabled;
        }
        catch (Exception exception)
        {
            OverlayLog.Write("tray: cannot read the auto start entry", exception);
            return false;
        }
    }

    // ---- Icon -------------------------------------------------------------

    /// <summary>
    /// Converts the bundled artwork into an icon handle and caches the ICO
    /// file in the application data folder.
    /// </summary>
    private IntPtr CreateIconHandle()
    {
        try
        {
            using var stream = ResourceLoader.OpenAsset("puppy_maltese.png");
            if (stream is null)
            {
                OverlayLog.Write("tray: the artwork is missing");
                return IntPtr.Zero;
            }

            using var artwork = SKBitmap.Decode(stream);
            if (artwork is null)
            {
                OverlayLog.Write("tray: the artwork cannot be decoded");
                return IntPtr.Zero;
            }

            var bytes = BuildIconBytes(artwork, IconSize);

            // Keep a copy in the application data folder: the icon is a
            // rebuild of the artwork, and having it on disk makes it easy to
            // inspect (and to reuse for the task bar icon later on).
            try
            {
                Directory.CreateDirectory(CacheDirectory);
                File.WriteAllBytes(CachePath, bytes);
            }
            catch (Exception exception)
            {
                OverlayLog.Write("tray: cannot write the icon cache", exception);
            }

            // The cached file is the primary source: it is a real icon file,
            // so the shell can also pick it up for the task bar.
            var handle = LoadImage(
                IntPtr.Zero,
                CachePath,
                ImageIcon,
                IconSize,
                IconSize,
                LrLoadFromFile);
            if (handle != IntPtr.Zero)
            {
                _ownsIconHandle = true;
                return handle;
            }

            // Fallback: build the icon straight from the bytes in memory.
            var buffer = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, buffer, bytes.Length);
                handle = CreateIconFromResourceEx(
                    buffer,
                    (uint)bytes.Length,
                    true,
                    IconResourceVersion,
                    0,
                    0);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }

            if (handle != IntPtr.Zero)
            {
                _ownsIconHandle = true;
            }

            return handle;
        }
        catch (Exception exception)
        {
            OverlayLog.Write("tray: cannot build the icon", exception);
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Renders the head of the artwork into a square bitmap.
    /// </summary>
    /// <param name="artwork">The decoded artwork.</param>
    /// <param name="size">The edge length of the square icon.</param>
    /// <returns>The rendered bitmap.</returns>
    private static SKBitmap RenderIcon(SKBitmap artwork, int size)
    {
        var target = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);

        // The artwork is a full body; an icon wants the head only. Crop the
        // upper half of the sprite and fit it into the square.
        var cropTop = artwork.Height * 0.06f;
        var cropHeight = artwork.Height * 0.52f;
        var source = new SKRect(0, cropTop, artwork.Width, cropTop + cropHeight);

        var side = size * 0.92f;
        var inset = (size - side) / 2f;
        var destination = new SKRect(inset, inset, inset + side, inset + side);

        using var paint = new SKPaint
        {
            IsAntialias = true,
            FilterQuality = SKFilterQuality.Medium,
        };
        using var image = SKImage.FromBitmap(artwork);

        // Note the order: SkiaSharp takes the source rectangle first and the
        // destination second.
        canvas.DrawImage(image, source, destination, paint);

        return target;
    }

    /// <summary>
    /// Builds a classic 32 bit ICO file (an <c>ICONDIR</c> plus a
    /// <c>BITMAPINFOHEADER</c> with an XOR bitmap and an AND mask).
    /// </summary>
    /// <param name="artwork">The decoded artwork.</param>
    /// <param name="size">The edge length of the square icon.</param>
    /// <returns>The bytes of the ICO file.</returns>
    private static byte[] BuildIconBytes(SKBitmap artwork, int size)
    {
        using var scaled = RenderIcon(artwork, size);

        // The XOR bitmap of an icon is stored bottom-up and in the BGRA order.
        var xor = new byte[size * size * 4];
        var maskRowBytes = ((size + 31) / 32) * 4;
        var mask = new byte[maskRowBytes * size];

        for (var y = 0; y < size; y++)
        {
            var fileRow = size - 1 - y;
            var xorOffset = fileRow * size * 4;
            var maskOffset = fileRow * maskRowBytes;

            for (var x = 0; x < size; x++)
            {
                var color = scaled.GetPixel(x, y);
                var offset = xorOffset + (x * 4);
                xor[offset + 0] = color.Blue;
                xor[offset + 1] = color.Green;
                xor[offset + 2] = color.Red;
                xor[offset + 3] = color.Alpha;

                // The AND mask marks the fully transparent pixels.
                if (color.Alpha == 0)
                {
                    mask[maskOffset + (x / 8)] |= (byte)(0x80 >> (x % 8));
                }
            }
        }

        var image = new byte[40 + xor.Length + mask.Length];
        WriteInt32(image, 0, 40);                     // biSize
        WriteInt32(image, 4, size);                  // biWidth
        WriteInt32(image, 8, size * 2);              // biHeight (XOR + AND)
        WriteInt16(image, 12, 1);                    // biPlanes
        WriteInt16(image, 14, 32);                   // biBitCount
        WriteInt32(image, 16, 0);                    // biCompression (BI_RGB)
        WriteInt32(image, 20, xor.Length + mask.Length);
        Buffer.BlockCopy(xor, 0, image, 40, xor.Length);
        Buffer.BlockCopy(mask, 0, image, 40 + xor.Length, mask.Length);

        var file = new byte[22 + image.Length];
        WriteInt16(file, 0, 0);                      // idReserved
        WriteInt16(file, 2, 1);                      // idType: icon
        WriteInt16(file, 4, 1);                      // idCount
        file[6] = (byte)size;
        file[7] = (byte)size;
        file[8] = 0;                                 // bColorCount
        file[9] = 0;                                 // bReserved
        WriteInt16(file, 10, 1);                     // wPlanes
        WriteInt16(file, 12, 32);                    // wBitCount
        WriteInt32(file, 14, image.Length);          // dwBytesInRes
        WriteInt32(file, 18, 22);                    // dwImageOffset
        Buffer.BlockCopy(image, 0, file, 22, image.Length);

        return file;
    }

    private static void WriteInt16(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
    }

    private static void WriteInt32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
        buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
    }

    // ---- Lifetime ---------------------------------------------------------

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            Hide();
        }
        catch (Exception exception)
        {
            OverlayLog.Write("tray: cannot remove the icon", exception);
        }

        try
        {
            _source?.RemoveHook(OnWindowMessage);
            _source?.Dispose();
        }
        catch (Exception exception)
        {
            OverlayLog.Write("tray: cannot dispose the message window", exception);
        }

        _source = null;

        if (_ownsIconHandle && _iconHandle != IntPtr.Zero)
        {
            DestroyIcon(_iconHandle);
        }

        _iconHandle = IntPtr.Zero;
        _ownsIconHandle = false;
    }

    // ---- Interop ----------------------------------------------------------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;

        public int dwState;
        public int dwStateMask;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;

        public uint uTimeoutOrVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;

        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;

        public NotifyIconData()
        {
            cbSize = 0;
            hWnd = IntPtr.Zero;
            uID = 0;
            uFlags = 0;
            uCallbackMessage = 0;
            hIcon = IntPtr.Zero;
            szTip = string.Empty;
            dwState = 0;
            dwStateMask = 0;
            szInfo = string.Empty;
            uTimeoutOrVersion = 0;
            szInfoTitle = string.Empty;
            dwInfoFlags = 0;
            guidItem = Guid.Empty;
            hBalloonIcon = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NotifyIconData lpData);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenuW(
        IntPtr hMenu,
        uint uFlags,
        UIntPtr uIDNewItem,
        string? lpNewItem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint TrackPopupMenuEx(
        IntPtr hmenu,
        uint fuFlags,
        int x,
        int y,
        IntPtr hwnd,
        IntPtr lptpm);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "LoadImageW")]
    private static extern IntPtr LoadImage(
        IntPtr hInstance,
        string lpszName,
        uint uType,
        int cxDesired,
        int cyDesired,
        uint fuLoad);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconFromResourceEx(
        IntPtr hres,
        uint cbRes,
        [MarshalAs(UnmanagedType.Bool)] bool fIcon,
        uint dwVer,
        int cxDesired,
        int cyDesired);
}

using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace LinePuppyDuo.Platform.Windows;

/// <summary>
/// The battery / AC state of the machine.
/// </summary>
/// <param name="BatteryPercent">
/// Battery charge percentage, 0..100. <c>255</c> means "unknown" (a desktop
/// without a battery), which is normalised to <paramref name="HasBattery"/> =
/// <c>false</c>.
/// </param>
/// <param name="HasBattery">False for desktops that report no battery.</param>
/// <param name="OnAcPower">True when the machine is plugged in.</param>
public readonly record struct PowerStatus(int BatteryPercent, bool HasBattery, bool OnAcPower);

/// <summary>
/// Reads the machine's power state.
/// </summary>
/// <remarks>
/// The Android original reads <c>BatteryManager.BATTERY_PROPERTY_CAPACITY</c>
/// and listens for <c>ACTION_BATTERY_CHANGED</c>. On Windows the equivalent is
/// <c>GetSystemPowerStatus</c>; the "changed" event comes from
/// <see cref="SystemEvents.PowerModeChanged"/>.
/// </remarks>
public static class PowerMonitor
{
    private const byte BatteryFlagNoSystemBattery = 128;
    private const byte BatteryFlagUnknown = 255;
    private const byte AcLineOffline = 0;

    /// <summary>Reads the current power state.</summary>
    public static PowerStatus Read()
    {
        var status = new SYSTEM_POWER_STATUS();
        if (!GetSystemPowerStatus(ref status))
        {
            return new PowerStatus(100, false, true);
        }

        var hasBattery = (status.BatteryFlag & BatteryFlagNoSystemBattery) == 0
            && status.BatteryLifePercent != BatteryFlagUnknown;

        return new PowerStatus(
            hasBattery ? status.BatteryLifePercent : 100,
            hasBattery,
            status.ACLineStatus != AcLineOffline);
    }

    /// <summary>Raised when the power source or charge level changes.</summary>
    public static event Action<PowerStatus>? Changed;

    /// <summary>
    /// True while the <see cref="SystemEvents"/> handler is attached.
    ///
    /// The flag is written on the UI thread and read from the polling
    /// thread, so it is volatile. The atomic claim is done through the
    /// interlocked mirror <see cref="_subscriptionState"/>: a plain
    /// "if (_subscribed) return;" would let two threads attach the handler
    /// at the same time, and every power change would then be reported
    /// twice.
    /// </summary>
    private static volatile bool _subscribed;

    /// <summary>
    /// The interlocked mirror of <see cref="_subscribed"/>: 0 = no handler
    /// attached, 1 = handler attached. It is a plain int on purpose: a
    /// volatile field can not be passed by reference without raising
    /// CS0420, and the interlocked operations provide the memory barriers.
    /// </summary>
    private static int _subscriptionState;

    /// <summary>
    /// The thread that attached the handler.
    ///
    /// SystemEvents keeps a hidden window on the thread that subscribed and
    /// pumps the power events through the message loop of that thread, so
    /// the handler may only be removed on that very thread.
    /// </summary>
    private static int _subscribedThreadId;

    /// <summary>Starts listening for power changes. Safe to call repeatedly.</summary>
    public static void Start()
    {
        if (_subscribed)
        {
            return;
        }

        // Exactly one caller attaches the handler: the compare-exchange is
        // the atomic claim, so a second Start() on another thread can not
        // attach the handler a second time.
        if (Interlocked.CompareExchange(ref _subscriptionState, 1, 0) != 0)
        {
            return;
        }

        try
        {
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            Volatile.Write(ref _subscribedThreadId, Environment.CurrentManagedThreadId);
            _subscribed = true;
        }
        catch
        {
            // The subscription failed: give the claim back, so that a later
            // Start() may try again.
            Interlocked.Exchange(ref _subscriptionState, 0);
            _subscribed = false;
            throw;
        }
    }

    /// <summary>Stops listening for power changes.</summary>
    public static void Stop()
    {
        if (!_subscribed)
        {
            return;
        }

        var currentThreadId = Environment.CurrentManagedThreadId;
        if (Volatile.Read(ref _subscribedThreadId) != currentThreadId)
        {
            // SystemEvents delivers the power events through the message
            // pump of the thread that subscribed, so the handler may only be
            // removed there. The subscription is therefore moved over to the
            // calling thread (removed and added again), which keeps the
            // invariant that the handler is attached and removed by the
            // same thread. The next Stop() on that thread removes it for
            // good. In practice Start() and Stop() both run on the UI
            // thread, so this path is never taken.
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            Volatile.Write(ref _subscribedThreadId, currentThreadId);
            Diagnostics.OverlayLog.Write(
                "power monitor: the subscription moved to another thread");
            return;
        }

        // Only one caller removes the handler, so it is never removed twice.
        if (Interlocked.Exchange(ref _subscriptionState, 0) == 0)
        {
            return;
        }

        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _subscribed = false;
    }

    private static void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        try
        {
            Changed?.Invoke(Read());
        }
        catch (Exception exception)
        {
            Diagnostics.OverlayLog.Write("power change dispatch failed", exception);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(ref SYSTEM_POWER_STATUS lpSystemPowerStatus);
}

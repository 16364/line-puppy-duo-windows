using LinePuppyDuo.Core.Interaction;
using Xunit;

namespace LinePuppyDuo.Tests.Interaction;

/// <summary>
/// Regression tests for the real tap state machine.
/// </summary>
/// <remarks>
/// <para>
/// These used to live in <c>service/TapDetectorTest.kt</c> against a hand-written
/// "pure port" of the service logic. The port did not model the single-tap
/// settle callback that clears the burst counter, so the test suite stayed
/// green while the dizzy reaction was unreachable on a real device.
/// </para>
///
/// <para>
/// These tests now drive <see cref="TapStateMachine"/> -- the class the service
/// actually uses -- so the behaviour under test is the behaviour that ships.
/// </para>
///
/// <para>
/// Ported 1:1 from
/// <c>app/src/test/java/com/linepuppy/app/overlay/TapStateMachineTest.kt</c>;
/// every Kotlin test case has exactly one counterpart here.
/// </para>
/// </remarks>
public class TapStateMachineTest
{
    private const long SettleMs = 260L;

    /// <summary>Drive a tap and let the settle window elapse.</summary>
    private static TapEvent TapAt(TapStateMachine machine, long nowMs)
    {
        var tapEvent = machine.OnTap(nowMs);
        if (tapEvent != TapEvent.Pending)
        {
            return tapEvent;
        }

        return machine.OnSettle(nowMs + SettleMs);
    }

    [Fact]
    public void SingleTap_SettlesAsASingleTap()
    {
        var machine = new TapStateMachine();
        Assert.Equal(TapEvent.SingleTap, TapAt(machine, 0L));
    }

    [Fact]
    public void TwoQuickTaps_SettleAsADoubleTap()
    {
        var machine = new TapStateMachine();
        Assert.Equal(TapEvent.Pending, machine.OnTap(0L));
        Assert.Equal(TapEvent.Pending, machine.OnTap(200L));
        Assert.Equal(TapEvent.DoubleTap, machine.OnSettle(200L + SettleMs));
    }

    [Fact]
    public void ASlowSecondTap_StaysTwoSingleTaps()
    {
        var machine = new TapStateMachine();
        Assert.Equal(TapEvent.SingleTap, TapAt(machine, 0L));

        // Well outside the double-tap window.
        Assert.Equal(TapEvent.SingleTap, TapAt(machine, 5_000L));
    }

    [Fact]
    public void FiveRapidTaps_TriggerTheDizzyReaction()
    {
        var machine = new TapStateMachine();
        Assert.Equal(TapEvent.Pending, machine.OnTap(0L));
        Assert.Equal(TapEvent.Pending, machine.OnTap(120L));
        Assert.Equal(TapEvent.Pending, machine.OnTap(240L));
        Assert.Equal(TapEvent.Pending, machine.OnTap(360L));

        // The fifth tap fires immediately, no settle needed.
        Assert.Equal(TapEvent.Dizzy, machine.OnTap(480L));
    }

    [Fact]
    public void TheDizzyReaction_NeedsFiveTapsInsideTheBurstWindow()
    {
        var machine = new TapStateMachine();
        machine.OnTap(0L);
        machine.OnTap(120L);
        machine.OnTap(240L);
        machine.OnTap(360L);

        // The fifth tap lands outside the two second window, so the oldest tap
        // is pruned and the burst never completes.
        Assert.Equal(TapEvent.Pending, machine.OnTap(2_500L));
        Assert.Equal(TapEvent.SingleTap, machine.OnSettle(2_500L + SettleMs));
    }

    [Fact]
    public void ADoubleTapThatArrivesAfterTheSettle_StillOpensTheChat()
    {
        var machine = new TapStateMachine();

        // First tap settles on its own (slow double tap).
        Assert.Equal(TapEvent.SingleTap, TapAt(machine, 0L));

        // Second tap lands inside the double-tap window but after the first
        // settle callback already fired.
        Assert.Equal(TapEvent.Pending, machine.OnTap(300L));
        Assert.Equal(TapEvent.DoubleTap, machine.OnSettle(300L + SettleMs));
    }

    [Fact]
    public void ThreeQuickTaps_AreABurstRatherThanADoubleTap()
    {
        var machine = new TapStateMachine();
        Assert.Equal(TapEvent.Pending, machine.OnTap(0L));
        Assert.Equal(TapEvent.Pending, machine.OnTap(150L));
        Assert.Equal(TapEvent.Pending, machine.OnTap(300L));

        // Three taps never open the chat input; the pet just reacts.
        Assert.Equal(TapEvent.SingleTap, machine.OnSettle(300L + SettleMs));
    }

    [Fact]
    public void Reset_ClearsTheBurst()
    {
        var machine = new TapStateMachine();
        machine.OnTap(0L);
        machine.OnTap(120L);
        machine.OnTap(240L);
        machine.OnTap(360L);
        machine.Reset();

        // The counter started over, so the next tap is only the first one.
        Assert.Equal(TapEvent.SingleTap, TapAt(machine, 500L));
    }
}

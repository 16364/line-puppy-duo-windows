namespace LinePuppyDuo.Core.Interaction;

/// <summary>
/// The outcome of feeding a tap into the <see cref="TapStateMachine"/>.
/// </summary>
/// <remarks>
/// Ported 1:1 from the Kotlin <c>sealed interface TapStateMachine.Event</c>.
/// The sealed hierarchy collapses into a flat enum here; every case keeps its
/// original meaning, and the enum's ordinal order follows the Kotlin
/// declaration order so the two ports stay easy to compare.
/// </remarks>
public enum TapEvent
{
    /// <summary>More taps may still arrive; wait for the settle deadline.</summary>
    Pending,

    /// <summary>Nothing to report.</summary>
    None,

    /// <summary>A single tap settled; play the character's reaction.</summary>
    SingleTap,

    /// <summary>A double tap settled; open the chat input.</summary>
    DoubleTap,

    /// <summary>The burst threshold was reached; play the dizzy reaction.</summary>
    Dizzy,
}

/// <summary>
/// Pure tap state machine for the desktop pet.
/// </summary>
/// <remarks>
/// <para>Three gestures share a single tap stream:</para>
/// <list type="bullet">
///   <item><description>single tap -&gt; play the character's reaction</description></item>
///   <item><description>double tap -&gt; open the floating chat input</description></item>
///   <item><description>N-tap burst -&gt; the "dizzy" reaction</description></item>
/// </list>
///
/// <para><b>Why the double tap has to wait</b></para>
///
/// <para>
/// A double tap and the first two taps of a burst are *indistinguishable* at
/// the moment the second tap arrives: both are "two taps in quick succession".
/// The only way to tell them apart is to wait until the tap stream goes quiet.
/// </para>
///
/// <para>
/// That is why the burst check runs on every tap (it can fire immediately once
/// the Nth tap lands) while the double tap is only confirmed when the stream
/// settles. The previous implementation reset the burst counter inside the
/// single-tap settle callback, which made the two windows overlap:
/// <c>DOUBLE_TAP_GAP_MS</c> (420ms) was larger than the settle delay (330ms), so
/// every tap that could have extended a burst had already been discarded.
/// The dizzy state was therefore unreachable on a real device.
/// </para>
///
/// <para>
/// This class has no platform dependencies and is unit tested directly, so the
/// behaviour under test is the behaviour that ships.
/// </para>
///
/// <para>
/// Ported 1:1 from <c>app/src/main/java/com/linepuppy/app/overlay/TapStateMachine.kt</c>.
/// </para>
/// </remarks>
public sealed class TapStateMachine
{
    /// <summary>Maximum gap between the two taps of a double tap, in milliseconds.</summary>
    public const long DefaultDoubleTapGapMs = 600L;

    /// <summary>Length of the burst window, in milliseconds.</summary>
    public const long DefaultRapidTapWindowMs = 2000L;

    /// <summary>Number of taps inside the burst window that triggers the dizzy reaction.</summary>
    public const int DefaultRapidTapCount = 5;

    private readonly long _doubleTapGapMs;
    private readonly long _rapidWindowMs;
    private readonly int _rapidCount;

    /// <summary>
    /// Timestamps of the recent taps, oldest first. Only taps inside
    /// <see cref="_rapidWindowMs"/> are kept, so this stays short in practice.
    /// </summary>
    private readonly List<long> _taps;

    /// <summary>
    /// Timestamp of the newest tap that has not produced its single-tap
    /// reaction yet. Kept separate from <see cref="_taps"/> because the tap list
    /// survives a settle (so a late second tap can still complete a double tap)
    /// while the reaction itself must fire only once per tap.
    /// </summary>
    private long _unacknowledgedTapMs = -1L;

    /// <summary>
    /// Creates a tap state machine.
    /// </summary>
    /// <param name="doubleTapGapMs">
    /// Maximum gap between two taps for them to count as a double tap.
    /// </param>
    /// <param name="rapidWindowMs">
    /// Length of the burst window; taps older than this are dropped.
    /// </param>
    /// <param name="rapidCount">
    /// Number of taps inside the burst window that triggers the dizzy reaction.
    /// </param>
    public TapStateMachine(
        long doubleTapGapMs = DefaultDoubleTapGapMs,
        long rapidWindowMs = DefaultRapidTapWindowMs,
        int rapidCount = DefaultRapidTapCount)
    {
        _doubleTapGapMs = doubleTapGapMs;
        _rapidWindowMs = rapidWindowMs;
        _rapidCount = rapidCount;
        _taps = new List<long>(rapidCount + 1);
    }

    /// <summary>Record a tap and report whether the burst threshold was reached.</summary>
    /// <param name="nowMs">Timestamp of the tap, in milliseconds.</param>
    /// <returns>
    /// <see cref="TapEvent.Dizzy"/> when the burst threshold was reached,
    /// otherwise <see cref="TapEvent.Pending"/>.
    /// </returns>
    public TapEvent OnTap(long nowMs)
    {
        Prune(nowMs);
        _taps.Add(nowMs);
        _unacknowledgedTapMs = nowMs;

        if (_taps.Count >= _rapidCount)
        {
            Reset();
            return TapEvent.Dizzy;
        }
        return TapEvent.Pending;
    }

    /// <summary>
    /// Called when the tap stream has been quiet for one settle window.
    /// Reports the double tap if exactly two taps landed inside the double-tap
    /// window, otherwise delivers the pending single-tap reaction.
    /// </summary>
    /// <param name="nowMs">Timestamp of the settle, in milliseconds.</param>
    /// <returns>
    /// <see cref="TapEvent.DoubleTap"/>, <see cref="TapEvent.SingleTap"/> or
    /// <see cref="TapEvent.None"/>.
    /// </returns>
    public TapEvent OnSettle(long nowMs)
    {
        Prune(nowMs);

        // Exactly two taps: a candidate double tap. Three or more taps mean
        // the user is machine-gunning towards the burst reaction, so the chat
        // input must not open.
        if (_taps.Count == 2)
        {
            var last = _taps[1];
            var secondLast = _taps[0];
            if (last - secondLast <= _doubleTapGapMs)
            {
                Reset();
                return TapEvent.DoubleTap;
            }
        }

        if (_unacknowledgedTapMs >= 0L)
        {
            _unacknowledgedTapMs = -1L;
            return TapEvent.SingleTap;
        }
        return TapEvent.None;
    }

    /// <summary>Drop every recorded tap; used when the overlay is dismissed.</summary>
    public void Reset()
    {
        _taps.Clear();
        _unacknowledgedTapMs = -1L;
    }

    /// <summary>Number of taps currently inside the burst window.</summary>
    /// <returns>The number of recorded taps that were not pruned yet.</returns>
    public int BurstSize() => _taps.Count;

    private void Prune(long nowMs)
    {
        // Strictly greater: a tap exactly `rapidWindowMs` old is still inside
        // the window. The Kotlin original uses `>` here and the boundary is
        // part of the behaviour, so it is kept as-is.
        while (_taps.Count > 0 && nowMs - _taps[0] > _rapidWindowMs)
        {
            _taps.RemoveAt(0);
        }
    }
}

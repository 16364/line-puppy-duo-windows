namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// A monotonic millisecond clock with the Kotlin frame-delta clamp.
///
/// The Kotlin original drives its frame loop from <c>Choreographer</c> and
/// clamps the delta there:
/// <c>val dt = elapsed.coerceIn(0L, MAX_FRAME_DT_MS)</c>. The clamp keeps a
/// long stall (a drag, a GC pause, a sleeping laptop) from teleporting the
/// animation; the value is ported unchanged as
/// <see cref="MaxFrameDeltaMs"/>.
/// </summary>
public sealed class AnimationClock
{
    /// <summary>
    /// The maximum delta a single frame may advance the clock by
    /// (Kotlin <c>MAX_FRAME_DT_MS</c>).
    /// </summary>
    public const int MaxFrameDeltaMs = 48;

    private long _lastNowMs;
    private bool _started;

    /// <summary>Milliseconds elapsed since the clock was started.</summary>
    public long NowMs { get; private set; }

    /// <summary>Seconds elapsed since the clock was started.</summary>
    public double ElapsedSeconds => NowMs / 1000.0;

    /// <summary>The (clamped) delta of the last <see cref="Advance"/> call.</summary>
    public int LastDeltaMs { get; private set; }

    /// <summary>True once the clock has been started.</summary>
    public bool Started => _started;

    /// <summary>
    /// Advances the clock to <paramref name="nowMs"/> and returns the clamped
    /// delta.
    /// </summary>
    /// <remarks>
    /// The very first call reports a delta of 0, exactly like the Kotlin frame
    /// callback (<c>val elapsed = if (lastFrameMs == 0L) 0L else now - lastFrameMs</c>).
    /// </remarks>
    /// <param name="nowMs">A monotonic timestamp, in milliseconds.</param>
    /// <returns>The clamped delta, in milliseconds.</returns>
    public int Advance(long nowMs)
    {
        if (!_started)
        {
            _started = true;
            _lastNowMs = nowMs;
            LastDeltaMs = 0;
            return 0;
        }

        long elapsed = nowMs - _lastNowMs;
        _lastNowMs = nowMs;
        if (elapsed < 0)
        {
            elapsed = 0;
        }
        else if (elapsed > MaxFrameDeltaMs)
        {
            elapsed = MaxFrameDeltaMs;
        }

        LastDeltaMs = (int)elapsed;
        NowMs += LastDeltaMs;
        return LastDeltaMs;
    }

    /// <summary>Resets the clock back to its initial state.</summary>
    public void Reset()
    {
        _started = false;
        _lastNowMs = 0;
        NowMs = 0;
        LastDeltaMs = 0;
    }
}

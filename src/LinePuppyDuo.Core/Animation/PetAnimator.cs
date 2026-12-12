using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// The animation engine: the 13-state machine, the per-frame simulation
/// (breathing, blinking, ear spring, tail, drag damping, the character
/// switch "poof"), the particle system and the whole-body transforms.
///
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/ui/overlay/LinePuppyView.kt</c>.
/// Everything that draws pixels (the Android <c>Canvas</c> calls) is
/// deliberately <em>not</em> part of this class - this module only computes
/// what a frame should look like; the rasteriser lives in another module.
///
/// <para><b>Time base.</b> The animator runs on a relative millisecond
/// timeline that starts at 0 on the first <see cref="Tick(long, int)"/> call.
/// The Kotlin original used the absolute <c>SystemClock.uptimeMillis()</c>,
/// which is not available (and not portable) here; the relative timeline
/// keeps every comparison (<c>now - startedAt</c>) exactly equivalent.</para>
///
/// <para><b>Frame rate independence.</b> <see cref="TimeSeconds"/> accumulates
/// the <em>real</em> delta time, so lowering the frame rate (the Kotlin
/// original runs IDLE / SLEEP at 30 fps and everything else at 60 fps) does
/// not change the rhythm of the animation - every sine wave is driven by this
/// clock.</para>
/// </summary>
public sealed class PetAnimator
{
    // ---- Constants (Kotlin companion object of LinePuppyView) ----

    /// <summary>The size of the design space (Kotlin <c>DESIGN_SIZE</c>).</summary>
    public const float DesignSize = 140f;

    /// <summary>The ground line the pet stands on (Kotlin <c>GROUND_Y</c>).</summary>
    public const float GroundY = 126f;

    /// <summary>The maximum number of simultaneously alive particles.</summary>
    public const int MaxParticles = ParticlePool.Capacity;

    /// <summary>When the character is swapped during the "poof" (ms).</summary>
    public const long PoofSwapMs = 180L;

    /// <summary>When the "poof" ends and the signature starts (ms).</summary>
    public const long PoofTotalMs = 360L;

    /// <summary>
    /// The height of the artwork inside the design space; it is the same value
    /// as <see cref="ArtworkLayout.TargetHeight"/> and is used to turn a
    /// scale change into a "one physical pixel" threshold.
    /// </summary>
    public const float ArtworkHeightUnits = 114f;

    /// <summary>
    /// The maximum delta a single frame may advance the simulation by
    /// (Kotlin <c>MAX_FRAME_DT_MS</c>).
    /// </summary>
    public const int MaxFrameDeltaMs = 48;

    /// <summary>The breathing period while the pet is idle.</summary>
    public const float BreathPeriodIdle = 3.4f;

    /// <summary>The breathing period while the pet sleeps.</summary>
    public const float BreathPeriodSleep = 5.4f;

    /// <summary>The breathing amplitude while the pet idles or sleeps.</summary>
    public const float BreathAmplitudeCalm = .05f;

    /// <summary>The breathing amplitude in every other state.</summary>
    public const float BreathAmplitudeActive = .026f;

    /// <summary>How long a single blink takes (ms).</summary>
    public const long BlinkDurationMs = 130L;

    /// <summary>The shortest gap between two blinks (ms).</summary>
    public const long BlinkMinIntervalMs = 2500L;

    /// <summary>The longest gap between two blinks (ms).</summary>
    public const long BlinkMaxIntervalMs = 4000L;

    /// <summary>The delay before the very first blink (ms).</summary>
    public const long BlinkFirstDelayMs = 3000L;

    /// <summary>The drag damping factor applied every frame.</summary>
    public const float DragDamping = .82f;

    /// <summary>The signature bias of the Maltese when the user taps.</summary>
    public const int TapSignatureBiasMaltese = 45;

    /// <summary>The signature bias of the Golden Retriever when the user taps.</summary>
    public const int TapSignatureBiasGoldenRetriever = 55;

    private const float TwoPi = (float)Math.PI * 2f;

    /// <summary>
    /// The extra tap reactions of the Maltese (Kotlin
    /// <c>MALTESE_EXTRA_REACTIONS</c>).
    /// </summary>
    public static IReadOnlyList<PuppyState> MalteseExtraReactions { get; } = new[]
    {
        PuppyState.Happy,
        PuppyState.Wave,
        PuppyState.Jump,
        PuppyState.Laugh,
        PuppyState.Spin,
    };

    /// <summary>
    /// The extra tap reactions of the Golden Retriever (Kotlin
    /// <c>GOLDEN_EXTRA_REACTIONS</c>).
    /// </summary>
    public static IReadOnlyList<PuppyState> GoldenRetrieverExtraReactions { get; } = new[]
    {
        PuppyState.Happy,
        PuppyState.Jump,
        PuppyState.Laugh,
        PuppyState.Wave,
        PuppyState.Spin,
    };

    // ---- State ----

    private readonly Random _random;
    private readonly ParticlePool _particles = new();

    private PuppyCharacter _currentCharacter;
    private PuppyState _state = PuppyState.Idle;
    private long _stateStartedMs;
    private long _stateDurationMs;
    private PuppyCharacter? _pendingCharacter;

    private bool _collapsedMode;
    private bool _poofActive;
    private bool _poofSwapped;
    private long _poofStartMs;
    private float _poofScale = 1f;

    private bool _facingLeft;
    private float _earSpring;
    private float _tailAngle;
    private float _dragVx;
    private float _dragVy;

    private float _breathScale = 1f;
    private long _blinkStartMs = -1L;
    private long _blinkNextMs;
    private bool _blinkScheduled;
    private float _timeSec;
    private float _pixelsPerDesignUnit;
    private long _lastParticleMs;

    private long _nowMs;
    private long _clockBaseMs;
    private bool _started;

    // ---- "did anything visibly change" reference snapshot ----
    // The snapshot is updated by the renderer after it actually drew a frame
    // (CommitFrame), so the comparison is against what is on screen.

    private PuppyState _drawnState = PuppyState.Idle;
    private PuppyCharacter _drawnCharacter;
    private float _drawnBreath = 1f;
    private bool _drawnPoofActive;
    private float _drawnPoofScale = 1f;
    private bool _drawnBlink;
    private bool _drawnFacingLeft;
    private bool _drawnCollapsed;

    /// <summary>
    /// Creates an animator.
    /// </summary>
    /// <param name="initialCharacter">The character that starts on screen.</param>
    /// <param name="random">
    /// The random source used for the particle spawning and the tap
    /// reactions. Pass a seeded instance to get reproducible runs.
    /// </param>
    public PetAnimator(
        PuppyCharacter initialCharacter = PuppyCharacter.Maltese,
        Random? random = null)
    {
        _currentCharacter = initialCharacter;
        _drawnCharacter = initialCharacter;
        _random = random ?? new Random();
    }

    // ---- Read-only state ----

    /// <summary>The current animation state.</summary>
    public PuppyState State => _state;

    /// <summary>The character that is on screen.</summary>
    public PuppyCharacter Character => _currentCharacter;

    /// <summary>The animation phase clock, in seconds.</summary>
    public double TimeSeconds => _timeSec;

    /// <summary>
    /// How long the current state has been playing, in seconds.
    /// </summary>
    /// <remarks>
    /// The 3D sprite sheets use it to pick the frame of the current state.
    /// </remarks>
    public double StateElapsedSeconds => Math.Max(0.0, (_nowMs - _stateStartedMs) / 1000.0);

    /// <summary>The current breathing scale factor.</summary>
    public float BreathScale => _breathScale;

    /// <summary>The simulated ear swing angle, in degrees.</summary>
    public float EarSpring => _earSpring;

    /// <summary>The simulated tail angle, in degrees.</summary>
    public float TailAngle => _tailAngle;

    /// <summary>True while the pet is blinking.</summary>
    public bool Blinking => _blinkStartMs >= 0L;

    /// <summary>True when the artwork is mirrored.</summary>
    public bool FacingLeft => _facingLeft;

    /// <summary>True while a character switch ("poof") is running.</summary>
    public bool PoofActive => _poofActive;

    /// <summary>The character-switch scale (1 when no switch is running).</summary>
    public float PoofScale => _poofScale;

    /// <summary>True while the pet is collapsed into a side tab.</summary>
    public bool Collapsed => _collapsedMode;

    /// <summary>The horizontal drag velocity, in design units per frame.</summary>
    public float DragVelocityX => _dragVx;

    /// <summary>The vertical drag velocity, in design units per frame.</summary>
    public float DragVelocityY => _dragVy;

    /// <summary>The relative time of the animation, in milliseconds.</summary>
    public long NowMs => _nowMs;

    /// <summary>The particle pool (a live view of the current particles).</summary>
    public IReadOnlyList<Particle> Particles => _particles.Particles;

    /// <summary>
    /// How many physical pixels one design unit covers.
    /// </summary>
    /// <remarks>
    /// The Kotlin original updates this in <c>onSizeChanged</c> / <c>onDraw</c>
    /// and uses it to compute the "one physical pixel" threshold of the
    /// dirty-frame check. The renderer has to keep it up to date.
    /// </remarks>
    public float PixelsPerDesignUnit
    {
        get => _pixelsPerDesignUnit;
        set => _pixelsPerDesignUnit = value;
    }

    /// <summary>
    /// Raised whenever the state changes (Kotlin <c>onStateChanged</c>).
    /// </summary>
    public event Action<PuppyState>? StateChanged;

    // ---- Public control surface ----

    /// <summary>
    /// Plays a state with its default duration
    /// (Kotlin <c>playState(state)</c>).
    /// </summary>
    /// <param name="newState">The state to play.</param>
    public void PlayState(PuppyState newState) =>
        PlayState(newState, DefaultDuration(newState));

    /// <summary>
    /// Plays a state for a given duration.
    /// </summary>
    /// <remarks>
    /// Does nothing while a character switch is running - the Kotlin original
    /// bails out with <c>if (poofActive) return</c>.
    /// </remarks>
    /// <param name="newState">The state to play.</param>
    /// <param name="durationMs">
    /// The duration in milliseconds; <c>0</c> means "until something else
    /// changes it".
    /// </param>
    public void PlayState(PuppyState newState, long durationMs)
    {
        if (_poofActive)
        {
            return;
        }

        SetStateInternal(newState, durationMs);
    }

    /// <summary>Plays the signature move for 2800 ms.</summary>
    public void PlaySignature() => PlayState(PuppyState.Signature, 2800L);

    /// <summary>
    /// The single tap reaction.
    /// </summary>
    /// <remarks>
    /// The Maltese prefers the heart (45% chance), the Golden Retriever
    /// prefers the happy wiggle (55%); otherwise one of the extra reactions
    /// is picked at random.
    /// </remarks>
    public void PlayTapReaction()
    {
        if (_poofActive)
        {
            return;
        }

        int roll = _random.Next(100);
        // Each breed keeps its signature bias; extra reactions make repeated
        // taps look different from each other.
        bool maltese = _currentCharacter == PuppyCharacter.Maltese;
        int signatureBias = maltese
            ? TapSignatureBiasMaltese
            : TapSignatureBiasGoldenRetriever;
        if (roll < signatureBias)
        {
            PlaySignature();
            return;
        }

        IReadOnlyList<PuppyState> extra = maltese
            ? MalteseExtraReactions
            : GoldenRetrieverExtraReactions;
        PlayState(extra[_random.Next(extra.Count)]);
    }

    /// <summary>
    /// Starts the character switch: a smoke "poof", the character swap after
    /// 180 ms and the signature move after 360 ms.
    /// </summary>
    /// <param name="newCharacter">The character to switch to.</param>
    public void SwitchCharacter(PuppyCharacter newCharacter)
    {
        if (newCharacter == _currentCharacter || _poofActive)
        {
            return;
        }

        _pendingCharacter = newCharacter;
        _poofActive = true;
        _poofSwapped = false;
        _poofStartMs = _nowMs;
        _poofScale = 1f;
        SetStateInternal(PuppyState.Idle, 0L);
        _particles.Clear();
        SpawnSmoke(9);
    }

    /// <summary>
    /// Switches the character immediately, without the "poof" effect.
    /// </summary>
    /// <remarks>
    /// Ported from the Kotlin <c>setCharacter()</c> override: it resets the
    /// state to IDLE and does <em>not</em> raise <see cref="StateChanged"/>.
    /// </remarks>
    /// <param name="character">The new character.</param>
    public void SetCharacter(PuppyCharacter character)
    {
        if (_currentCharacter == character && !_poofActive)
        {
            return;
        }

        _poofActive = false;
        _poofSwapped = false;
        _pendingCharacter = null;
        _currentCharacter = character;
        _state = PuppyState.Idle;
        _stateStartedMs = _nowMs;
        _stateDurationMs = 0L;
        _particles.Clear();
    }

    /// <summary>Sets the facing direction.</summary>
    /// <param name="left">True to mirror the artwork.</param>
    public void SetFacingLeft(bool left) => _facingLeft = left;

    /// <summary>
    /// Sets the drag velocity in design units.
    /// </summary>
    /// <param name="dx">Horizontal drag velocity, in design units.</param>
    /// <param name="dy">Vertical drag velocity, in design units.</param>
    public void SetDragVector(float dx, float dy)
    {
        _dragVx = dx;
        _dragVy = dy;
    }

    /// <summary>
    /// Sets the drag velocity in physical pixels.
    /// </summary>
    /// <param name="dxPx">Horizontal drag velocity, in pixels.</param>
    /// <param name="dyPx">Vertical drag velocity, in pixels.</param>
    /// <param name="pixelsPerDesignUnit">
    /// How many pixels one design unit covers; the Kotlin original uses the
    /// reciprocal of its <c>unit</c> field.
    /// </param>
    public void SetDragVectorPixels(float dxPx, float dyPx, float pixelsPerDesignUnit)
    {
        float scale = pixelsPerDesignUnit > 0f ? 1f / pixelsPerDesignUnit : 1f;
        _dragVx = dxPx * scale;
        _dragVy = dyPx * scale;
    }

    /// <summary>Stops the drag inertia.</summary>
    public void ClearDrag()
    {
        _dragVx = 0f;
        _dragVy = 0f;
    }

    /// <summary>Switches into the talking state (until something else changes it).</summary>
    public void StartTalking() => PlayState(PuppyState.Talking, 0L);

    /// <summary>Leaves the talking state.</summary>
    public void StopTalking()
    {
        if (_state == PuppyState.Talking)
        {
            PlayState(PuppyState.Idle, 0L);
        }
    }

    /// <summary>
    /// The equivalent of the Kotlin <c>setVisualState()</c> hook: the service
    /// tells the pet whether the user is dragging it.
    /// </summary>
    /// <param name="dragged">True while the pet is being dragged.</param>
    public void SetDragged(bool dragged)
    {
        if (dragged)
        {
            PlayState(PuppyState.Dragged, 0L);
        }
        else if (_state == PuppyState.Dragged)
        {
            PlayState(PuppyState.Idle, 0L);
        }
    }

    /// <summary>
    /// Collapses the pet into a small side tab.
    /// </summary>
    /// <remarks>
    /// The window manager shrinks the view, so the 140 unit design space
    /// scales the whole cutout down automatically; the particles are
    /// suppressed in tab mode.
    /// </remarks>
    /// <param name="collapsed">True when the pet is collapsed.</param>
    public void SetCollapsed(bool collapsed)
    {
        _collapsedMode = collapsed;
        if (collapsed)
        {
            _particles.Clear();
        }
    }

    /// <summary>Releases the animator (Kotlin <c>release()</c>).</summary>
    public void Release()
    {
        StateChanged = null;
        _particles.Clear();
    }

    // ---- Frame loop ----

    /// <summary>
    /// Advances the simulation by one frame and answers "did anything
    /// visibly change?".
    /// </summary>
    /// <remarks>
    /// The snapshot that the comparison uses is updated by
    /// <see cref="CommitFrame"/>, which the renderer calls after it actually
    /// drew the frame - skipped frames therefore do not move the reference
    /// and the change accumulates until it crosses the threshold.
    /// </remarks>
    /// <param name="nowMs">A monotonic timestamp, in milliseconds.</param>
    /// <param name="dtMs">
    /// The elapsed time since the previous frame; it is clamped to
    /// <c>[0, <see cref="MaxFrameDeltaMs"/>]</c> exactly like the Kotlin frame
    /// callback does.
    /// </param>
    /// <returns>True when the frame has to be redrawn.</returns>
    public bool Tick(long nowMs, int dtMs)
    {
        if (!_started)
        {
            _started = true;
            _clockBaseMs = nowMs;
        }

        _nowMs = nowMs - _clockBaseMs;
        return TickCore(ClampDelta(dtMs));
    }

    /// <summary>
    /// Advances the simulation by one frame using a delta only (no external
    /// timestamp).
    /// </summary>
    /// <param name="dtMs">
    /// The elapsed time since the previous frame, clamped to
    /// <c>[0, <see cref="MaxFrameDeltaMs"/>]</c>.
    /// </param>
    /// <returns>True when the frame has to be redrawn.</returns>
    public bool Tick(int dtMs)
    {
        _started = true;
        int clamped = ClampDelta(dtMs);
        _nowMs += clamped;
        return TickCore(clamped);
    }

    /// <summary>
    /// Records the frame that was actually drawn, so the next
    /// <see cref="Tick(long, int)"/> compares against it
    /// (Kotlin <c>rememberDrawnFrame()</c>).
    /// </summary>
    public void CommitFrame()
    {
        _drawnState = _state;
        _drawnCharacter = _currentCharacter;
        _drawnBreath = _breathScale;
        _drawnPoofActive = _poofActive;
        _drawnPoofScale = _poofScale;
        _drawnBlink = _blinkStartMs >= 0L;
        _drawnFacingLeft = _facingLeft;
        _drawnCollapsed = _collapsedMode;
    }

    /// <summary>
    /// Builds the description of the current frame for the rasteriser.
    /// </summary>
    /// <returns>The frame.</returns>
    public PetFrame BuildFrame()
    {
        Transform2D breath = Transform2D.Identity.Scale(_breathScale, _breathScale, 70f, GroundY);
        Transform2D state = breath.Concat(BuildStateTransform());
        Transform2D poof = _poofActive && _poofSwapped
            ? Transform2D.Identity.Scale(_poofScale, _poofScale, 70f, 108f)
            : Transform2D.Identity;
        Transform2D facing = _facingLeft
            ? Transform2D.Identity.Scale(-1f, 1f, 70f, 70f)
            : Transform2D.Identity;
        Transform2D body = state.Concat(poof).Concat(facing);

        return new PetFrame(
            _state,
            _currentCharacter,
            _timeSec,
            body,
            _facingLeft,
            _poofScale,
            _state == PuppyState.Eat,
            1f,
            _particles.Particles)
        {
            StateTransform = state,
            PoofTransform = poof,
            FacingTransform = facing,
            StateElapsedSeconds = StateElapsedSeconds,
            BreathScale = _breathScale,
            EarSpring = _earSpring,
            TailAngle = _tailAngle,
            Blinking = _blinkStartMs >= 0L,
            PoofActive = _poofActive,
        };
    }

    // ---- Simulation ----

    private bool TickCore(int dtMs)
    {
        float dtSec = dtMs / 1000f;
        _timeSec += dtSec;

        // v1.5.2: amplify every motion so the cutout reads as livelier.
        float breathPeriod = _state == PuppyState.Sleep ? BreathPeriodSleep : BreathPeriodIdle;
        float breathAmp = _state == PuppyState.Idle || _state == PuppyState.Sleep
            ? BreathAmplitudeCalm
            : BreathAmplitudeActive;
        _breathScale = 1f + Sin(_timeSec * TwoPi / breathPeriod) * breathAmp;

        if (!_blinkScheduled)
        {
            // The Kotlin original schedules the first blink 3 s after the view
            // was constructed; the relative time base makes that "3 s after
            // the first frame".
            _blinkNextMs = _nowMs + BlinkFirstDelayMs;
            _blinkScheduled = true;
        }

        if (_blinkStartMs < 0L && _nowMs >= _blinkNextMs)
        {
            _blinkStartMs = _nowMs;
            _blinkNextMs = _nowMs + BlinkMinIntervalMs + _random.Next(1500);
        }

        if (_blinkStartMs >= 0L && _nowMs - _blinkStartMs >= BlinkDurationMs)
        {
            _blinkStartMs = -1L;
        }

        if (_stateDurationMs > 0L && _nowMs - _stateStartedMs >= _stateDurationMs)
        {
            SetStateInternal(PuppyState.Idle, 0L);
        }

        if (_poofActive)
        {
            long elapsed = _nowMs - _poofStartMs;
            if (elapsed >= PoofSwapMs && !_poofSwapped)
            {
                if (_pendingCharacter.HasValue)
                {
                    _currentCharacter = _pendingCharacter.Value;
                }

                _poofSwapped = true;
            }

            if (elapsed >= PoofTotalMs)
            {
                _poofActive = false;
                _poofSwapped = false;
                _pendingCharacter = null;
                _poofScale = 1f;
                PlaySignature();
            }
            else if (_poofSwapped)
            {
                float progress = (float)(elapsed - PoofSwapMs) / (float)(PoofTotalMs - PoofSwapMs);
                if (progress < 0f)
                {
                    progress = 0f;
                }
                else if (progress > 1f)
                {
                    progress = 1f;
                }

                _poofScale = .80f + .20f * OvershootInterpolator.Interpolate(progress);
            }
        }

        _particles.Update(dtMs);
        SpawnParticlesIfNeeded();

        // Both breeds now have independent hanging ears, so both swing.
        float earTarget = _state switch
        {
            PuppyState.Walk => Sin(_timeSec * 8f) * 13f,
            PuppyState.Happy => Sin(_timeSec * 14f) * 22f,
            PuppyState.Signature => _currentCharacter == PuppyCharacter.GoldenRetriever
                ? Sin(_timeSec * 12f) * 24f
                : Sin(_timeSec * 10f) * 13f,
            PuppyState.Dragged => Math.Clamp(-_dragVx * 1.2f, -24f, 24f),
            PuppyState.Talking => Sin(_timeSec * 20f) * 7f,
            PuppyState.Sleep => 0f,
            PuppyState.Jump => Sin(_timeSec * 10f) * 15f,
            PuppyState.Spin => Sin(_timeSec * 16f) * 22f,
            PuppyState.Wave => Sin(_timeSec * 11f) * 24f,
            PuppyState.Laugh => Sin(_timeSec * 15f) * 19f,
            _ => Sin(_timeSec * 2.2f) * 4f,
        };
        _earSpring += (earTarget - _earSpring) * Math.Clamp(dtSec * 10f, 0f, 1f);

        // A small ball tail swings less than the old long tails did.
        _tailAngle = _state switch
        {
            PuppyState.Happy => Sin(_timeSec * 16f) * 28f,
            PuppyState.Signature => Sin(_timeSec * 12f) * 24f,
            PuppyState.Walk => Sin(_timeSec * 8f) * 13f,
            PuppyState.Dragged => Sin(_timeSec * 6f) * 10f,
            PuppyState.Jump => Sin(_timeSec * 10f) * 16f,
            PuppyState.Spin => Sin(_timeSec * 16f) * 26f,
            PuppyState.Wave => Sin(_timeSec * 11f) * 16f,
            PuppyState.Laugh => Sin(_timeSec * 15f) * 28f,
            _ => Sin(_timeSec * 2.2f) * 7f,
        };

        if (_state != PuppyState.Dragged)
        {
            _dragVx *= DragDamping;
            _dragVy *= DragDamping;
        }

        return HasVisibleChange();
    }

    /// <summary>
    /// The default duration of a state; <c>0</c> means "forever"
    /// (Kotlin <c>defaultDuration()</c>).
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The duration in milliseconds.</returns>
    public static long DefaultDuration(PuppyState state) => state switch
    {
        PuppyState.Idle => 0L,
        PuppyState.Walk => 7000L,
        PuppyState.Happy => 2400L,
        PuppyState.Eat => 3200L,
        PuppyState.Sleep => 0L,
        PuppyState.Dragged => 0L,
        PuppyState.Talking => 0L,
        PuppyState.Dizzy => 3000L,
        PuppyState.Signature => 2800L,
        PuppyState.Jump => 1500L,
        PuppyState.Spin => 2200L,
        PuppyState.Wave => 2400L,
        PuppyState.Laugh => 2600L,
        _ => 0L,
    };

    /// <summary>
    /// Whether the whole-body transform of a state changes continuously with
    /// time, so every frame has to be redrawn
    /// (Kotlin <c>stateHasTimeVaryingTransform()</c>).
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="character">The character that is on screen.</param>
    /// <returns>True when the transform is time varying.</returns>
    public static bool StateHasTimeVaryingTransform(PuppyState state, PuppyCharacter character) =>
        state switch
        {
            PuppyState.Eat or
            PuppyState.Dizzy or
            PuppyState.Walk or
            PuppyState.Talking or
            PuppyState.Jump or
            PuppyState.Spin or
            PuppyState.Wave or
            PuppyState.Laugh => true,
            // The Maltese bobs up and down during the signature, the Golden
            // Retriever only tilts - so only the Maltese needs a redraw per
            // frame.
            PuppyState.Signature => character == PuppyCharacter.Maltese,
            _ => false,
        };

    private void SetStateInternal(PuppyState newState, long durationMs)
    {
        _state = newState;
        _stateStartedMs = _nowMs;
        _stateDurationMs = durationMs;
        _particles.Clear();
        _lastParticleMs = _stateStartedMs;
        StateChanged?.Invoke(newState);
    }

    /// <summary>
    /// The whole-body transforms (Kotlin <c>applyStateTransform()</c>).
    /// </summary>
    /// <remarks>
    /// The v1.2 figure is one continuous soft-vinyl shell, so the leg motion
    /// is expressed as a small bob/tilt instead of moving individual leg
    /// capsules (which used to create a belly seam).
    ///
    /// <para>The calls are made in the same order as the Kotlin
    /// <c>canvas</c> calls, and <see cref="Transform2D.Concat"/> reproduces the
    /// Android/Skia convention (the latest call becomes the outermost
    /// matrix).</para>
    /// </remarks>
    /// <returns>The transform of the current state.</returns>
    private Transform2D BuildStateTransform()
    {
        float visualScale = PuppyCharacterInfo.VisualScale(_currentCharacter);
        Transform2D m = Transform2D.Identity.Scale(visualScale, visualScale, 70f, GroundY);

        switch (_state)
        {
            case PuppyState.Sleep:
                m = m.Scale(1f, .78f, 70f, GroundY)
                     .Translate(0f, 8f);
                break;
            case PuppyState.Eat:
                float dip = (Sin(_timeSec * 6f - 1.57f) + 1f) * 2.4f;
                m = m.Rotate(11f, 70f, GroundY)
                     .Translate(0f, dip);
                break;
            case PuppyState.Dragged:
                m = m.Translate(0f, -7f + Math.Clamp(_dragVy * .18f, -6f, 6f))
                     .Rotate(Math.Clamp(-_dragVx * .55f, -16f, 16f), 70f, 80f);
                break;
            case PuppyState.Signature:
                if (_currentCharacter == PuppyCharacter.GoldenRetriever)
                {
                    m = m.Rotate(-10f, 70f, GroundY)
                         .Translate(0f, 2.5f);
                }
                else
                {
                    m = m.Translate(0f, -Abs(Sin(_timeSec * 5f)) * 2.6f);
                }

                break;
            case PuppyState.Dizzy:
                m = m.Translate(Sin(_timeSec * 9f) * 4.5f, 0f);
                break;
            case PuppyState.Walk:
                m = m.Rotate(Sin(_timeSec * 8f) * 3.5f, 70f, GroundY)
                     .Translate(0f, -Abs(Sin(_timeSec * 8f)) * 3f);
                break;
            case PuppyState.Talking:
                m = m.Translate(0f, Sin(_timeSec * 18f) * 1.3f);
                break;
            // v1.5.2: amplified whole-body transforms for the four extra states.
            case PuppyState.Jump:
                float hop = Abs(Sin(_timeSec * 9f));
                m = m.Translate(0f, -hop * 26f)
                     .Rotate(Sin(_timeSec * 9f) * 6f, 70f, GroundY);
                break;
            case PuppyState.Spin:
                float turn = Cos(_timeSec * 10f);
                m = m.Scale(turn, 1f, 70f, 80f)
                     .Translate(0f, -Abs(Sin(_timeSec * 10f)) * 5f);
                break;
            case PuppyState.Wave:
                m = m.Rotate(Sin(_timeSec * 11f) * 13f, 70f, GroundY);
                break;
            case PuppyState.Laugh:
                float bounce = Abs(Sin(_timeSec * 13f));
                m = m.Scale(1f + bounce * .10f, 1f - bounce * .08f, 70f, GroundY)
                     .Translate(0f, -bounce * 3.5f);
                break;
        }

        return m;
    }

    /// <summary>
    /// Decides whether this frame differs from what is currently on screen.
    /// </summary>
    /// <remarks>
    /// The ear and tail angles deliberately <b>do not</b> take part in this
    /// decision: the current artwork renderer only draws the original cutout,
    /// so <c>earSpring</c> / <c>tailAngle</c> merely keep the <c>draw()</c>
    /// call contract alive and are never painted. Using them as a "dirty"
    /// condition would only trigger pointless redraws. The values that really
    /// affect the picture are: the breathing scale, the whole-body transform,
    /// the particles, the switch "poof", the character / facing / collapsed
    /// state.
    /// </remarks>
    /// <returns>True when the frame has to be redrawn.</returns>
    private bool HasVisibleChange()
    {
        if (_state != _drawnState)
        {
            return true;
        }

        if (_currentCharacter != _drawnCharacter)
        {
            return true;
        }

        if (_poofActive != _drawnPoofActive)
        {
            return true;
        }

        if (_poofActive && Abs(_poofScale - _drawnPoofScale) > ScaleEpsilon())
        {
            return true;
        }

        if ((_blinkStartMs >= 0L) != _drawnBlink)
        {
            return true;
        }

        if (Abs(_breathScale - _drawnBreath) > ScaleEpsilon())
        {
            return true;
        }

        if (_particles.Count > 0)
        {
            return true;
        }

        if (_facingLeft != _drawnFacingLeft)
        {
            return true;
        }

        if (_collapsedMode != _drawnCollapsed)
        {
            return true;
        }

        if (_state == PuppyState.Dragged)
        {
            return true;
        }

        if (StateHasTimeVaryingTransform(_state, _currentCharacter))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// The visible threshold of a scale change: a change of less than one
    /// physical pixel is not worth a redraw. The artwork is about
    /// <c>unit * 114</c> pixels tall on screen.
    /// </summary>
    /// <returns>The threshold.</returns>
    private float ScaleEpsilon()
    {
        float artworkPx = _pixelsPerDesignUnit * ArtworkHeightUnits;
        return artworkPx > 1f ? 1f / artworkPx : 0.0025f;
    }

    // ---- Particle simulation ----

    private void SpawnParticlesIfNeeded()
    {
        if (_poofActive || _collapsedMode)
        {
            return;
        }

        long interval = _state switch
        {
            PuppyState.Happy => 140L,
            // Both signatures now emit floating petals/hearts tinted to the
            // character's prop colour instead of the old generic star.
            PuppyState.Signature => 120L,
            PuppyState.Eat => 420L,
            PuppyState.Sleep => 520L,
            PuppyState.Jump => 150L,
            PuppyState.Spin => 120L,
            PuppyState.Wave => 200L,
            PuppyState.Laugh => 130L,
            _ => 0L,
        };

        if (interval == 0L || _nowMs - _lastParticleMs < interval)
        {
            return;
        }

        _lastParticleMs = _nowMs;
        switch (_state)
        {
            case PuppyState.Happy:
            case PuppyState.Signature:
            case PuppyState.Wave:
            case PuppyState.Laugh:
                SpawnHeart();
                break;
            case PuppyState.Eat:
                SpawnNote();
                break;
            case PuppyState.Sleep:
                SpawnZzz();
                break;
            case PuppyState.Jump:
            case PuppyState.Spin:
                SpawnSpark();
                break;
        }
    }

    private void SpawnHeart()
    {
        _particles.Spawn(
            ParticleType.Heart,
            70f + _random.Next(-18, 19),
            36f + _random.Next(-5, 6),
            _random.NextSingle() * 14f - 7f,
            -20f - _random.NextSingle() * 12f,
            1050f + _random.NextSingle() * 300f,
            1.05f + _random.NextSingle() * .55f,
            _random.NextSingle() * 50f - 25f);
    }

    private void SpawnNote()
    {
        _particles.Spawn(
            ParticleType.Note,
            70f + _random.Next(-16, 17),
            40f + _random.Next(-4, 5),
            _random.NextSingle() * 6f - 3f,
            -17f - _random.NextSingle() * 5f,
            1250f + _random.NextSingle() * 250f,
            .9f + _random.NextSingle() * .4f,
            0f);
    }

    private void SpawnZzz()
    {
        _particles.Spawn(
            ParticleType.Zzz,
            86f + _random.NextSingle() * 5f,
            43f + _random.NextSingle() * 4f,
            2f + _random.NextSingle() * 3f,
            -10f - _random.NextSingle() * 4f,
            1700f + _random.NextSingle() * 300f,
            .9f + _random.NextSingle() * .3f,
            0f);
    }

    /// <summary>v1.5.0: twinkling four-point star for JUMP / SPIN.</summary>
    private void SpawnSpark()
    {
        _particles.Spawn(
            ParticleType.Star,
            70f + _random.Next(-26, 27),
            40f + _random.Next(-6, 7),
            _random.NextSingle() * 12f - 6f,
            -14f - _random.NextSingle() * 14f,
            700f + _random.NextSingle() * 350f,
            .7f + _random.NextSingle() * .7f,
            _random.NextSingle() * 60f - 30f);
    }

    private void SpawnSmoke(int count)
    {
        for (int index = 0; index < count; index++)
        {
            float angle = index * TwoPi / count + _random.NextSingle() * .4f;
            float speed = 16f + _random.NextSingle() * 22f;
            _particles.Spawn(
                ParticleType.Smoke,
                70f + _random.NextSingle() * 8f - 4f,
                74f + _random.NextSingle() * 10f - 5f,
                Cos(angle) * speed,
                Sin(angle) * speed,
                360f,
                5.5f + _random.NextSingle() * 4f,
                angle);
        }
    }

    // ---- Helpers ----

    private static int ClampDelta(int dtMs)
    {
        if (dtMs < 0)
        {
            return 0;
        }

        return dtMs > MaxFrameDeltaMs ? MaxFrameDeltaMs : dtMs;
    }

    // Kotlin's kotlin.math.sin/cos for Float evaluate in double precision and
    // narrow the result back to Float - this port does exactly the same so
    // the two implementations agree.
    private static float Sin(float value) => (float)Math.Sin(value);

    private static float Cos(float value) => (float)Math.Cos(value);

    private static float Abs(float value) => MathF.Abs(value);
}

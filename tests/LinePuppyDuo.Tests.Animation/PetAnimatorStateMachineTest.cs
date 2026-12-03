using System.Reflection;
using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Locks the <see cref="PetAnimator"/> state machine: <c>PlayState</c> wiring,
/// the default state durations, timed states falling back to <c>Idle</c>, the
/// four "play forever" states, the <c>StateChanged</c> event contract and the
/// auxiliary control surface (<c>SetCharacter</c>, <c>SetDragged</c>,
/// <c>StartTalking</c>/<c>StopTalking</c>, <c>Release</c>, tap reactions).
/// </summary>
/// <remarks>
/// Tests drive the animator through its timestamp tick
/// (<see cref="PetAnimator.Tick(long, int)"/>) so the state timers advance by
/// exact millisecond amounts and never depend on wall-clock time.
/// </remarks>
public class PetAnimatorStateMachineTest
{
    private static readonly FieldInfo StateDurationField =
        typeof(PetAnimator).GetField("_stateDurationMs", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static readonly FieldInfo StateStartedField =
        typeof(PetAnimator).GetField("_stateStartedMs", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static long DurationOf(PetAnimator animator) => (long)StateDurationField.GetValue(animator)!;

    private static long StartedOf(PetAnimator animator) => (long)StateStartedField.GetValue(animator)!;

    /// <summary>Starts the relative timeline at 0 so timestamps are absolute test amounts.</summary>
    private static PetAnimator NewAnimator(PuppyCharacter character = PuppyCharacter.Maltese)
    {
        var animator = new PetAnimator(character, new Random(1234));
        animator.Tick(0L, 0);
        return animator;
    }

    [Theory]
    [InlineData(PuppyState.Idle, 0L)]
    [InlineData(PuppyState.Walk, 7000L)]
    [InlineData(PuppyState.Happy, 2400L)]
    [InlineData(PuppyState.Eat, 3200L)]
    [InlineData(PuppyState.Sleep, 0L)]
    [InlineData(PuppyState.Dragged, 0L)]
    [InlineData(PuppyState.Talking, 0L)]
    [InlineData(PuppyState.Dizzy, 3000L)]
    [InlineData(PuppyState.Signature, 2800L)]
    [InlineData(PuppyState.Jump, 1500L)]
    [InlineData(PuppyState.Spin, 2200L)]
    [InlineData(PuppyState.Wave, 2400L)]
    [InlineData(PuppyState.Laugh, 2600L)]
    public void default_duration_matches_the_kotlin_table(PuppyState state, long expectedMs)
    {
        Assert.Equal(expectedMs, PetAnimator.DefaultDuration(state));
    }

    [Theory]
    [InlineData(PuppyState.Idle, 0L)]
    [InlineData(PuppyState.Walk, 7000L)]
    [InlineData(PuppyState.Happy, 2400L)]
    [InlineData(PuppyState.Eat, 3200L)]
    [InlineData(PuppyState.Sleep, 0L)]
    [InlineData(PuppyState.Dragged, 0L)]
    [InlineData(PuppyState.Talking, 0L)]
    [InlineData(PuppyState.Dizzy, 3000L)]
    [InlineData(PuppyState.Signature, 2800L)]
    [InlineData(PuppyState.Jump, 1500L)]
    [InlineData(PuppyState.Spin, 2200L)]
    [InlineData(PuppyState.Wave, 2400L)]
    [InlineData(PuppyState.Laugh, 2600L)]
    public void play_state_sets_the_state_and_its_default_duration(PuppyState state, long expectedMs)
    {
        var animator = NewAnimator();

        animator.PlayState(state);

        Assert.Equal(state, animator.State);
        Assert.Equal(expectedMs, DurationOf(animator));
        Assert.Equal(0L, StartedOf(animator));
    }

    [Fact]
    public void an_explicit_duration_overrides_the_default()
    {
        var animator = NewAnimator();

        animator.PlayState(PuppyState.Happy, 500L);

        Assert.Equal(PuppyState.Happy, animator.State);
        Assert.Equal(500L, DurationOf(animator));
    }

    [Fact]
    public void a_timed_state_falls_back_to_idle_at_the_exact_deadline()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy); // 2400 ms

        animator.Tick(2399L, 0);
        Assert.Equal(PuppyState.Happy, animator.State);

        animator.Tick(2400L, 0);
        Assert.Equal(PuppyState.Idle, animator.State);
        Assert.Equal(0L, DurationOf(animator));
    }

    [Fact]
    public void a_custom_timed_state_falls_back_to_idle_at_the_exact_deadline()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Jump, 150L);

        animator.Tick(149L, 0);
        Assert.Equal(PuppyState.Jump, animator.State);

        animator.Tick(150L, 0);
        Assert.Equal(PuppyState.Idle, animator.State);
    }

    [Theory]
    [InlineData(PuppyState.Idle)]
    [InlineData(PuppyState.Sleep)]
    [InlineData(PuppyState.Dragged)]
    [InlineData(PuppyState.Talking)]
    public void the_zero_duration_states_never_time_out(PuppyState state)
    {
        var animator = NewAnimator();
        animator.PlayState(state);

        animator.Tick(100_000L, 0);

        Assert.Equal(state, animator.State);
        Assert.Equal(0L, DurationOf(animator));
    }

    [Fact]
    public void play_signature_uses_the_2800_ms_signature_duration()
    {
        var animator = NewAnimator();

        animator.PlaySignature();

        Assert.Equal(PuppyState.Signature, animator.State);
        Assert.Equal(2800L, DurationOf(animator));

        animator.Tick(2799L, 0);
        Assert.Equal(PuppyState.Signature, animator.State);

        animator.Tick(2800L, 0);
        Assert.Equal(PuppyState.Idle, animator.State);
    }

    [Fact]
    public void state_changed_fires_once_per_play_state_call()
    {
        var animator = NewAnimator();
        var seen = new List<PuppyState>();
        animator.StateChanged += state => seen.Add(state);

        animator.PlayState(PuppyState.Happy);
        Assert.Equal(new[] { PuppyState.Happy }, seen);

        animator.PlayState(PuppyState.Happy);
        Assert.Equal(new[] { PuppyState.Happy, PuppyState.Happy }, seen);
    }

    [Fact]
    public void a_timed_state_timeout_raises_the_idle_state_changed_event()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy, 100L);

        var seen = new List<PuppyState>();
        animator.StateChanged += state => seen.Add(state);

        animator.Tick(100L, 0);

        Assert.Equal(new[] { PuppyState.Idle }, seen);
    }

    [Fact]
    public void set_character_switches_immediately_without_a_state_changed_event()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);
        var seen = new List<PuppyState>();
        animator.StateChanged += state => seen.Add(state);

        animator.SetCharacter(PuppyCharacter.GoldenRetriever);

        Assert.Empty(seen);
        Assert.Equal(PuppyCharacter.GoldenRetriever, animator.Character);
        Assert.Equal(PuppyState.Idle, animator.State);
        Assert.Equal(0L, DurationOf(animator));
    }

    [Fact]
    public void set_character_to_the_same_character_is_a_no_op()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);

        animator.SetCharacter(PuppyCharacter.Maltese);

        Assert.Equal(PuppyState.Happy, animator.State);
        Assert.Equal(2400L, DurationOf(animator));
    }

    [Fact]
    public void set_dragged_enters_and_leaves_the_dragged_state()
    {
        var animator = NewAnimator();

        animator.SetDragged(true);
        Assert.Equal(PuppyState.Dragged, animator.State);

        animator.SetDragged(false);
        Assert.Equal(PuppyState.Idle, animator.State);
    }

    [Fact]
    public void leaving_the_drag_while_not_dragged_does_not_change_the_state()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);

        animator.SetDragged(false);

        Assert.Equal(PuppyState.Happy, animator.State);
    }

    [Fact]
    public void start_and_stop_talking_toggle_the_talking_state()
    {
        var animator = NewAnimator();

        animator.StartTalking();
        Assert.Equal(PuppyState.Talking, animator.State);
        Assert.Equal(0L, DurationOf(animator));

        animator.StopTalking();
        Assert.Equal(PuppyState.Idle, animator.State);
    }

    [Fact]
    public void stop_talking_while_not_talking_does_not_change_the_state()
    {
        var animator = NewAnimator();
        animator.PlayState(PuppyState.Happy);

        animator.StopTalking();

        Assert.Equal(PuppyState.Happy, animator.State);
    }

    [Fact]
    public void release_detaches_the_state_changed_listener()
    {
        var animator = NewAnimator();
        var seen = new List<PuppyState>();
        animator.StateChanged += state => seen.Add(state);

        animator.Release();
        animator.PlayState(PuppyState.Happy);

        Assert.Empty(seen);
    }

    [Theory]
    [InlineData(PuppyState.Eat, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Eat, PuppyCharacter.GoldenRetriever, true)]
    [InlineData(PuppyState.Dizzy, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Walk, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Talking, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Jump, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Spin, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Wave, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Laugh, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Signature, PuppyCharacter.Maltese, true)]
    [InlineData(PuppyState.Signature, PuppyCharacter.GoldenRetriever, false)]
    [InlineData(PuppyState.Idle, PuppyCharacter.Maltese, false)]
    [InlineData(PuppyState.Happy, PuppyCharacter.Maltese, false)]
    [InlineData(PuppyState.Sleep, PuppyCharacter.Maltese, false)]
    [InlineData(PuppyState.Dragged, PuppyCharacter.Maltese, false)]
    public void state_has_time_varying_transform_matches_the_kotlin_table(
        PuppyState state,
        PuppyCharacter character,
        bool expected)
    {
        Assert.Equal(expected, PetAnimator.StateHasTimeVaryingTransform(state, character));
    }

    [Fact]
    public void the_tap_reaction_stays_inside_the_breed_specific_reaction_set()
    {
        var allowed = new HashSet<PuppyState>(PetAnimator.MalteseExtraReactions) { PuppyState.Signature };
        var animator = new PetAnimator(PuppyCharacter.Maltese, new Random(1234));

        for (int index = 0; index < 200; index++)
        {
            animator.PlayTapReaction();
            Assert.Contains(animator.State, allowed);
        }
    }

    [Fact]
    public void the_golden_retriever_tap_reaction_stays_inside_its_reaction_set()
    {
        var allowed = new HashSet<PuppyState>(PetAnimator.GoldenRetrieverExtraReactions) { PuppyState.Signature };
        var animator = new PetAnimator(PuppyCharacter.GoldenRetriever, new Random(4321));

        for (int index = 0; index < 200; index++)
        {
            animator.PlayTapReaction();
            Assert.Contains(animator.State, allowed);
        }
    }

    [Fact]
    public void the_extra_reaction_tables_keep_their_kotlin_order()
    {
        Assert.Equal(
            new[]
            {
                PuppyState.Happy, PuppyState.Wave, PuppyState.Jump, PuppyState.Laugh, PuppyState.Spin,
            },
            PetAnimator.MalteseExtraReactions);
        Assert.Equal(
            new[]
            {
                PuppyState.Happy, PuppyState.Jump, PuppyState.Laugh, PuppyState.Wave, PuppyState.Spin,
            },
            PetAnimator.GoldenRetrieverExtraReactions);
    }
}

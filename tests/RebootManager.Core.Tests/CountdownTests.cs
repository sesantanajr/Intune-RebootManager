using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

/// <summary>Nobody may lose work to a restart that was not on the screen, and a restart the user scheduled stays theirs.</summary>
public sealed class CountdownTests
{
    private static readonly TimeSpan Minimum = TimeSpan.FromMilliseconds(RebootEngine.MinimumCountdownMs);

    /// <summary>In the warning phase, in front of the device, with the restart scheduled two hours ahead.</summary>
    private static (TestMachine Machine, DateTime At) Scheduled(Func<PolicySettings, PolicySettings>? change = null)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(change), TimeSpan.FromHours(125));
        m.Kernel = "first";
        m.Eval();
        var at = m.Now.AddHours(2);
        Assert.Equal(ActionCode.Accepted, m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Code);
        return (m, at);
    }

    private static TestMachine Counting()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { FirstInstallGraceHours = 0 })) { Kernel = "first" };
        m.Eval();
        m.RunUntil(d => d.State == EngineState.FinalWarning, TimeSpan.FromDays(8));
        return m;
    }

    [Fact]
    public void Scheduled_restart_on_time_happens_at_the_chosen_time()
    {
        var (m, at) = Scheduled();

        var d = m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromHours(3));

        Assert.Equal(at, d.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Scheduled_restart_missed_while_asleep_gets_a_whole_countdown()
    {
        var (m, _) = Scheduled();

        m.Advance(TimeSpan.FromHours(9), asleep: true);
        var d = m.Eval();

        Assert.Equal(EngineState.FinalWarning, d.State);
        Assert.Equal(m.Now.AddMinutes(m.Policy.FinalCountdownMinutes), d.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Countdown_that_ended_during_sleep_is_shown_again_on_every_resume()
    {
        var m = Counting();
        for (var i = 0; i < RebootEngine.MaxGraceExtensions + 3; i++)
        {
            m.Advance(TimeSpan.FromHours(3), asleep: true);
            var d = m.Eval();

            Assert.Null(d.Restart);
            Assert.True(d.CountdownEndsUtc - m.Now >= Minimum - TimeSpan.FromSeconds(1), $"resume {i}: {d.CountdownEndsUtc - m.Now}");
        }
    }

    [Fact]
    public void Countdown_that_ended_while_the_service_was_stopped_is_shown_again()
    {
        var m = Counting();

        m.Advance(TimeSpan.FromMinutes(m.Policy.FinalCountdownMinutes + 20)); // awake, but nothing evaluated and nothing was shown
        var d = m.Eval();

        Assert.Null(d.Restart);
        Assert.True(d.CountdownEndsUtc - m.Now >= Minimum - TimeSpan.FromSeconds(1));
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromMinutes(6));
    }

    [Fact]
    public void Countdown_is_evaluated_at_least_once_a_minute_and_ends_on_time()
    {
        var m = Counting();
        var ends = m.Eval().CountdownEndsUtc!.Value;

        var d = m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(1), x => Assert.True(x.NextEvaluation <= TimeSpan.FromMinutes(1), x.NextEvaluation.ToString()));

        Assert.NotNull(d.Restart);
        Assert.Equal(ends, m.Now, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void User_can_cancel_a_scheduled_restart()
    {
        var (m, _) = Scheduled();
        Assert.True(m.Eval().CanCancelSchedule);

        var r = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice");

        Assert.Equal(ActionCode.Accepted, r.Code);
        Assert.Null(r.Decision.ScheduledRestartUtc);
        Assert.False(r.Decision.CanCancelSchedule);
        Assert.True(r.Decision.CanSchedule);
        Assert.Contains(r.Decision.Events, e => e.Id == EventIds.ScheduleCancelled && e.Message.Contains("alice"));
        m.Advance(TimeSpan.FromHours(3));
        Assert.Null(m.Eval().CountdownEndsUtc);
    }

    [Fact]
    public void User_can_cancel_the_countdown_of_a_restart_they_scheduled()
    {
        var (m, _) = Scheduled();
        Assert.True(m.RunUntil(d => d.State == EngineState.FinalWarning, TimeSpan.FromHours(3)).CanCancelSchedule);

        var r = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice");

        Assert.True(r.Accepted);
        Assert.Null(r.Decision.CountdownEndsUtc);
        Assert.Equal(EngineState.Warning, r.Decision.State);
    }

    [Fact]
    public void Cancelling_after_the_deadline_starts_the_mandatory_countdown()
    {
        var (m, _) = Scheduled();
        m.Advance(TimeSpan.FromHours(50), asleep: true); // the deadline passed during sleep
        Assert.True(m.Eval().CanCancelSchedule);

        var d = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice").Decision;

        Assert.False(d.CanCancelSchedule);
        m.RunUntil(x => x.Restart is { UserInitiated: false }, TimeSpan.FromHours(2));
    }

    [Fact]
    public void Mandatory_countdown_cannot_be_cancelled()
    {
        var m = Counting();
        Assert.False(m.Eval().CanCancelSchedule);

        var r = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice");

        Assert.Equal(ActionCode.NotAllowed, r.Code);
        Assert.NotNull(r.Decision.CountdownEndsUtc);
        Assert.DoesNotContain(r.Decision.Events, e => e.Id == EventIds.ScheduleCancelled);
    }

    [Fact]
    public void Suspension_dated_in_the_future_by_a_wrong_clock_ends_within_a_day()
    {
        var m = Counting();
        m.State.RestartBlockedUntilUtc = m.Now.AddYears(3);
        Assert.Equal("RebootLoopProtection", m.RunUntil(d => d.DeferralReason is not null, TimeSpan.FromHours(1)).DeferralReason);

        m.RunUntil(d => d.Restart is not null, TimeSpan.FromHours(26));

        Assert.Null(m.State.RestartBlockedUntilUtc);
    }

    [Fact]
    public void Restarts_dated_in_the_future_do_not_count_for_loop_protection()
    {
        var m = Counting();
        for (var i = 0; i < RebootEngine.MaxAutomaticRestartsPer24Hours; i++)
        {
            m.State.RestartHistory.Add(new RestartRecord { Id = Guid.NewGuid(), RequestedUtc = m.Now.AddYears(1), ElapsedAtRequestMs = 1_000_000_000 });
        }

        Assert.NotNull(m.RunUntil(d => d.Restart is not null, TimeSpan.FromHours(1)).Restart);
    }
}

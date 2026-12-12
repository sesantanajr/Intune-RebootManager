using System.Globalization;
using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Simulation;

public enum SimulatedUser
{
    /// <summary>Snoozes every reminder while possible.</summary>
    AlwaysSnooze,

    /// <summary>Never interacts: reminders are ignored.</summary>
    Ignore,

    /// <summary>Restarts at the first reminder.</summary>
    RestartAtFirstReminder,
}

public sealed record SimulationStep(TimeSpan Uptime, DateTime UtcTime, EngineState State, Stage Stage, string What);

/// <summary>Runs the real engine against a virtual clock. It can never restart the machine: restart requests become a simulated
/// new kernel session. Used by RebootManager.Diagnostics.exe simulate and by the unit tests.</summary>
public sealed class Simulator
{
    public static IReadOnlyList<SimulationStep> Run(PolicySettings policy, SimulatedUser user, TimeSpan duration, DateTime startUtc, TimeSpan? startUptime = null)
    {
        var steps = new List<SimulationStep>();
        var state = new DeviceState();
        var engine = new RebootEngine(state);
        long kernelMs = (long)(startUptime ?? TimeSpan.FromMinutes(5)).TotalMilliseconds;
        var now = startUtc;
        var end = startUtc + duration;
        var session = new SessionInfo(1, "user", true, false, false, true);
        var guard = 0;
        while (now < end && guard++ < 100_000)
        {
            var ctx = Context(now, kernelMs, session);
            var d = engine.Evaluate(policy, ctx);
            foreach (var e in d.Events)
            {
                steps.Add(new SimulationStep(TimeSpan.FromMilliseconds(kernelMs), now, d.State, d.Stage, $"[{e.Id}] {e.Message}"));
            }

            if (d.NotificationDue)
            {
                steps.Add(new SimulationStep(TimeSpan.FromMilliseconds(kernelMs), now, d.State, d.Stage,
                    $"Notification #{d.NotificationSeq} ({d.Stage}); snoozes left {(d.SnoozesRemaining?.ToString(CultureInfo.InvariantCulture) ?? "until deadline")}; next snooze {(d.NextSnoozeMs is long n ? n / 60000 + " min" : "none")}; deadline {d.DeadlineUtc:yyyy-MM-dd HH:mm}Z"));
                ActionResult? r = null;
                if (user == SimulatedUser.RestartAtFirstReminder)
                {
                    r = engine.RestartNow(policy, ctx, "simulated user");
                }
                else if (user == SimulatedUser.AlwaysSnooze && d.CanSnooze)
                {
                    r = engine.Snooze(policy, ctx, null, "simulated user");
                }
                else if (d.Stage != Stage.FinalCountdown)
                {
                    r = engine.ReportNotification(policy, ctx, NotificationReport.Ignored, "simulation", "simulated user");
                }

                if (r is not null)
                {
                    foreach (var e in r.Decision.Events)
                    {
                        steps.Add(new SimulationStep(TimeSpan.FromMilliseconds(kernelMs), now, r.Decision.State, r.Decision.Stage, $"[{e.Id}] {e.Message}"));
                    }

                    d = r.Decision;
                }
            }

            if (d.Restart is RestartRequest req)
            {
                engine.OnRestartRequestResult(policy, ctx, req.Id, true, null);
                steps.Add(new SimulationStep(TimeSpan.FromMilliseconds(kernelMs), now, d.State, d.Stage,
                    $"SIMULATED restart ({req.Reason}; force apps: {req.ForceApplications}). No real restart is performed."));
                now = now.AddMinutes(2);
                kernelMs = 60_000;
                var boot = engine.Evaluate(policy, Context(now, kernelMs, session) with { Boot = new BootObservation { PreviousShutdown = ShutdownKind.Restart } });
                foreach (var e in boot.Events)
                {
                    steps.Add(new SimulationStep(TimeSpan.FromMilliseconds(kernelMs), now, boot.State, boot.Stage, $"[{e.Id}] {e.Message}"));
                }

                continue;
            }

            var step = (long)Math.Max(1000, d.NextEvaluation.TotalMilliseconds);
            now = now.AddMilliseconds(step);
            kernelMs += step;
        }

        return steps;
    }

    private static EvaluationContext Context(DateTime now, long kernelMs, SessionInfo session) => new()
    {
        UtcNow = now,
        BiasedMs = kernelMs,
        UnbiasedMs = kernelMs,
        Sessions = [session],
        Boot = new BootObservation { PreviousShutdown = ShutdownKind.Restart },
    };
}

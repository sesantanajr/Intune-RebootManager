using System.Globalization;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Engine;

/// <param name="NewCycle">A boot that satisfies the policy started a new cycle.</param>
/// <param name="Resumed">The device was asleep, hibernated or in Fast Startup since the last evaluation.</param>
/// <param name="Inconclusive">The boot information could not be read.</param>
/// <param name="SinceLastSeenMs">Time since the last evaluation in the same kernel session.</param>
public sealed record BootUpdate(bool NewCycle, bool Resumed, bool Inconclusive, long SinceLastSeenMs = 0);

/// <summary>Detects new kernel sessions, Fast Startup boots, resumes and clock changes, and decides whether a boot satisfies the policy.
/// A new kernel session is recognized by its identity, kept in a place that disappears with the kernel. The monotonic tick count and
/// the clock decide when an identity is missing. Sleep, hibernation, logoff, lock and user switching keep the same kernel session
/// and never reset the cycle.</summary>
public static class BootTracker
{
    public const long SleepDetectionMs = 60_000;

    /// <summary>Largest difference between the clock and the tick count that still proves that the same kernel kept running.</summary>
    private const long SameKernelToleranceMs = 15_000;

    public static bool HybridAccepted(PolicySettings p) =>
        p.AcceptHybridShutdown || p.BootValidationMode == BootValidationMode.RestartOrShutdown;

    public static bool IsAccepted(PolicySettings p, BootKind kind) => kind switch
    {
        BootKind.ColdBootAfterShutdown => p.AcceptFullShutdown,
        BootKind.HybridBoot => HybridAccepted(p),
        // Restart, unexpected power loss and unknown causes all start a new kernel session. Unknown is accepted on purpose:
        // when the cause cannot be determined the solution must not force an undue restart.
        _ => true,
    };

    public static BootUpdate Update(DeviceState s, EvaluationContext ctx, PolicySettings p, List<EngineEvent> ev)
    {
        var kernelBoot = ctx.UtcNow - TimeSpan.FromMilliseconds(ctx.BiasedMs);
        var tol = p.BootTimeToleranceSeconds * 1000L;
        var c = s.Cycle;
        if (c is null)
        {
            s.Cycle = c = NewCycle(kernelBoot, kernelBoot, BootKind.FirstObservation, 0, 0, ctx);
            c.FirstRunElapsedMs = c.ElapsedMs(p.UptimeCalculation, ctx.BiasedMs, ctx.UnbiasedMs);
            s.FirstSeenUtc ??= ctx.UtcNow;
            ev.Add(new EngineEvent(EventIds.BootValidated, EventLevel.Information,
                $"First observation of this device. Kernel boot {kernelBoot:O}; cycle {c.CycleId} starts at that boot."));
            AcceptHybridBoot(s, ctx, p, kernelBoot, ev);
            return new BootUpdate(true, false, !ctx.Boot.Available);
        }

        if (IsNewKernel(c, ctx, kernelBoot, tol))
        {
            var kind = ctx.Boot.PreviousShutdown switch
            {
                ShutdownKind.Restart => BootKind.ColdBootAfterRestart,
                ShutdownKind.PowerOff => BootKind.ColdBootAfterShutdown,
                ShutdownKind.Unexpected => BootKind.ColdBootUnexpected,
                _ => BootKind.ColdBootUnknownCause,
            };

            if (IsAccepted(p, kind))
            {
                if (c.RestartRequestId is Guid rid)
                {
                    ev.Add(new EngineEvent(EventIds.RestartConfirmed, EventLevel.Information,
                        $"Restart request {rid} confirmed: new kernel session started at {kernelBoot:O}."));
                }

                var prev = c;
                AddEndedKernel(prev, kernelBoot);
                s.Cycle = c = NewCycle(kernelBoot, kernelBoot, kind, 0, 0, ctx);
                KeepFirstRun(prev, c, p, ctx);
                c.State = prev.RestartRequestId is not null ? EngineState.RestartCompleted : EngineState.Monitoring;
                ev.Add(new EngineEvent(EventIds.BootValidated, EventLevel.Information,
                    $"Valid boot ({kind}) at {kernelBoot:O}. Previous cycle {prev.CycleId} closed; new cycle {c.CycleId}."));
                return new BootUpdate(true, false, !ctx.Boot.Available);
            }

            // Boot not accepted (full shutdown while AcceptFullShutdown is disabled): uptime keeps accumulating.
            if (c.CountdownUserScheduled)
            {
                // The user still wants this restart: it goes back from its countdown to the time of day that they chose.
                c.ScheduledRestartElapsedMs = c.CountdownEndsElapsedMs + c.ElapsedMs(UptimeCalculation.IncludeSleep, c.LastSeenBiasedMs, c.LastSeenUnbiasedMs)
                    - c.ElapsedMs(c.Clock ?? p.UptimeCalculation, c.LastSeenBiasedMs, c.LastSeenUnbiasedMs);
            }

            if (c.RestartRequestId is not null && !c.RestartRequestUserInitiated)
            {
                c.RestartAttempts = Math.Max(0, c.RestartAttempts - 1); // nothing stopped that restart, so it is not a failed attempt
            }

            AddEndedKernel(c, kernelBoot);
            c.KernelBootUtc = kernelBoot;
            c.KernelSessionId = null;
            c.ClearRestart();
            Touch(c, ctx);
            ev.Add(new EngineEvent(EventIds.BootNotAccepted, EventLevel.Warning,
                $"Boot at {kernelBoot:O} ({kind}) does not satisfy the policy (Accept Full Shutdown is disabled). Cycle {c.CycleId} continues."));
            return new BootUpdate(false, true, !ctx.Boot.Available);
        }

        // Same kernel session.
        if (Math.Abs((kernelBoot - c.KernelBootUtc).TotalMilliseconds) > tol)
        {
            ev.Add(new EngineEvent(EventIds.ClockChanged, EventLevel.Warning,
                $"System clock changed by {(kernelBoot - c.KernelBootUtc).TotalMinutes.ToString("F1", CultureInfo.InvariantCulture)} min. Deadlines use the monotonic clock and are not affected."));
            c.KernelBootUtc = kernelBoot;
        }

        if (AcceptHybridBoot(s, ctx, p, kernelBoot, ev))
        {
            return new BootUpdate(true, true, !ctx.Boot.Available);
        }

        var resumed = false;
        var slept = (ctx.BiasedMs - c.LastSeenBiasedMs) - (ctx.UnbiasedMs - c.LastSeenUnbiasedMs);
        if (slept > SleepDetectionMs)
        {
            resumed = true;
            ev.Add(new EngineEvent(EventIds.ResumeDetected, EventLevel.Information,
                $"Resume detected: the device was asleep, hibernated or in Fast Startup for {slept / 60000.0:F0} min. The cycle continues."));
        }

        if (ctx.Boot.LastHibernateResumeUtc is DateTime hr && hr != c.LastHibernateHandledUtc)
        {
            c.LastHibernateHandledUtc = hr;
            resumed = true;
        }

        var sinceLastSeen = ctx.BiasedMs - c.LastSeenBiasedMs;
        Touch(c, ctx);
        return new BootUpdate(false, resumed, !ctx.Boot.Available, sinceLastSeen);
    }

    /// <summary>Handles a Fast Startup boot that was not seen before.</summary>
    /// <returns>True when the policy accepts it and a new cycle began at that boot.</returns>
    private static bool AcceptHybridBoot(DeviceState s, EvaluationContext ctx, PolicySettings p, DateTime kernelBoot, List<EngineEvent> ev)
    {
        var c = s.Cycle!;
        // It belongs to the running kernel. It is another one when its time is another one, also an earlier one, even earlier than the
        // start of the kernel: the clock may have been set.
        if (ctx.Boot.LastHybridBootUtc is not DateTime hb || hb == c.LastHybridHandledUtc)
        {
            return false;
        }

        c.LastHybridHandledUtc = hb;
        if (!IsAccepted(p, BootKind.HybridBoot))
        {
            ev.Add(new EngineEvent(EventIds.BootNotAccepted, EventLevel.Information,
                $"Fast Startup boot at {hb:O} does not satisfy the policy (hybrid shutdown not accepted). The cycle continues."));
            return false;
        }

        var since = (long)Math.Max(0, (ctx.UtcNow - hb).TotalMilliseconds);
        var next = NewCycle(kernelBoot, hb, BootKind.HybridBoot, Math.Max(0, ctx.BiasedMs - since), Math.Max(0, ctx.UnbiasedMs - since), ctx);
        next.LastHybridHandledUtc = hb;
        KeepFirstRun(c, next, p, ctx);
        s.Cycle = next;
        ev.Add(new EngineEvent(EventIds.BootValidated, EventLevel.Information,
            $"Fast Startup boot at {hb:O} accepted by policy. Previous cycle {c.CycleId} closed; new cycle {next.CycleId}."));
        return true;
    }

    private static bool IsNewKernel(CycleState c, EvaluationContext ctx, DateTime kernelBoot, long tol)
    {
        if (ctx.BiasedMs < c.LastSeenBiasedMs)
        {
            return true; // the tick count never goes back while a kernel runs
        }

        var wallSinceSeen = (ctx.UtcNow - c.LastSeenUtc).TotalMilliseconds;
        if (ctx.KernelSessionId is not null && c.KernelSessionId is not null)
        {
            // Another identity is another kernel, unless the clock and the tick count advanced together since the last evaluation:
            // then the same kernel kept running and the identity was deleted and created again (reinstallation).
            return ctx.KernelSessionId != c.KernelSessionId &&
                Math.Abs(wallSinceSeen - (ctx.BiasedMs - c.LastSeenBiasedMs)) > SameKernelToleranceMs;
        }

        return wallSinceSeen > ctx.BiasedMs + tol && (kernelBoot - c.KernelBootUtc).TotalMilliseconds > tol;
    }

    /// <summary>Adds the kernel session that ended, and the time without one, to the time of the cycle.</summary>
    private static void AddEndedKernel(CycleState c, DateTime kernelBoot)
    {
        c.AccumulatedBiasedMs += Math.Max(0, c.LastSeenBiasedMs - c.AnchorBiasedMs) + (long)Math.Max(0, (kernelBoot - c.LastSeenUtc).TotalMilliseconds);
        c.AccumulatedUnbiasedMs += Math.Max(0, c.LastSeenUnbiasedMs - c.AnchorUnbiasedMs);
        c.AnchorBiasedMs = 0;
        c.AnchorUnbiasedMs = 0;
    }

    /// <summary>A boot does not end the grace period of the installation: the first run stays where it was, also before the cycle.</summary>
    private static void KeepFirstRun(CycleState from, CycleState to, PolicySettings p, EvaluationContext ctx) =>
        to.FirstRunElapsedMs = from.FirstRunElapsedMs - from.ElapsedMs(from.Clock ?? p.UptimeCalculation, ctx.BiasedMs, ctx.UnbiasedMs) +
            to.ElapsedMs(p.UptimeCalculation, ctx.BiasedMs, ctx.UnbiasedMs);

    internal static CycleState NewCycle(DateTime kernelBoot, DateTime validBoot, BootKind kind, long anchorBiased, long anchorUnbiased, EvaluationContext ctx)
    {
        var c = new CycleState
        {
            KernelBootUtc = kernelBoot,
            ValidBootUtc = validBoot,
            ValidBootKind = kind,
            AnchorBiasedMs = anchorBiased,
            AnchorUnbiasedMs = anchorUnbiased,
            LastHibernateHandledUtc = ctx.Boot.LastHibernateResumeUtc,
            LastTransitionUtc = ctx.UtcNow,
        };
        Touch(c, ctx);
        return c;
    }

    internal static void Touch(CycleState c, EvaluationContext ctx)
    {
        c.LastSeenBiasedMs = ctx.BiasedMs;
        c.LastSeenUnbiasedMs = ctx.UnbiasedMs;
        c.LastSeenUtc = ctx.UtcNow;
        c.KernelSessionId = ctx.KernelSessionId ?? c.KernelSessionId;
    }
}

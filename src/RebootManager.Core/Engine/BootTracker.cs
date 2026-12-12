using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Engine;

public sealed record BootUpdate(bool NewCycle, bool Resumed, bool Inconclusive);

/// <summary>Detects new kernel sessions, Fast Startup boots, resumes and clock changes, and decides whether a boot satisfies the policy.
/// A new kernel session is recognized when the monotonic tick count went backwards (it restarts from zero at every kernel boot),
/// or when the device was last seen before the current kernel started. Sleep, hibernation, logoff, lock and user switching keep
/// the same kernel session and never reset the cycle.</summary>
public static class BootTracker
{
    public const long SleepDetectionMs = 60_000;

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
            return new BootUpdate(true, false, !ctx.Boot.Available);
        }

        var wallSinceSeen = (ctx.UtcNow - c.LastSeenUtc).TotalMilliseconds;
        var tickWentBack = ctx.BiasedMs + tol < c.LastSeenBiasedMs;
        var seenBeforeThisKernel = wallSinceSeen > ctx.BiasedMs + tol && (kernelBoot - c.KernelBootUtc).TotalMilliseconds > tol;
        if (tickWentBack || seenBeforeThisKernel)
        {
            var kind = ctx.Boot.PreviousShutdown switch
            {
                ShutdownKind.Restart => BootKind.ColdBootAfterRestart,
                ShutdownKind.PowerOff => BootKind.ColdBootAfterShutdown,
                ShutdownKind.Unexpected => BootKind.ColdBootUnexpected,
                _ => BootKind.ColdBootUnknownCause,
            };

            if (c.RestartRequestId is Guid rid)
            {
                ev.Add(new EngineEvent(EventIds.RestartConfirmed, EventLevel.Information,
                    $"Restart request {rid} confirmed: new kernel session started at {kernelBoot:O}."));
            }

            if (IsAccepted(p, kind))
            {
                var prev = c;
                s.Cycle = c = NewCycle(kernelBoot, kernelBoot, kind, 0, 0, ctx);
                c.State = prev.RestartRequestId is not null ? EngineState.RestartCompleted : EngineState.Monitoring;
                ev.Add(new EngineEvent(EventIds.BootValidated, EventLevel.Information,
                    $"Valid boot ({kind}) at {kernelBoot:O}. Previous cycle {prev.CycleId} closed; new cycle {c.CycleId}."));
                return new BootUpdate(true, false, !ctx.Boot.Available);
            }

            // Boot not accepted (full shutdown while AcceptFullShutdown is disabled): uptime keeps accumulating.
            c.AccumulatedBiasedMs += Math.Max(0, c.LastSeenBiasedMs - c.AnchorBiasedMs) + (long)Math.Max(0, (kernelBoot - c.LastSeenUtc).TotalMilliseconds);
            c.AccumulatedUnbiasedMs += Math.Max(0, c.LastSeenUnbiasedMs - c.AnchorUnbiasedMs);
            c.AnchorBiasedMs = 0;
            c.AnchorUnbiasedMs = 0;
            c.KernelBootUtc = kernelBoot;
            c.LastHybridHandledUtc = null;
            c.LastHibernateHandledUtc = null;
            Touch(c, ctx);
            ev.Add(new EngineEvent(EventIds.BootNotAccepted, EventLevel.Warning,
                $"Boot at {kernelBoot:O} ({kind}) does not satisfy the policy (Accept Full Shutdown is disabled). Cycle {c.CycleId} continues."));
            return new BootUpdate(false, true, !ctx.Boot.Available);
        }

        // Same kernel session.
        if (Math.Abs((kernelBoot - c.KernelBootUtc).TotalMilliseconds) > tol)
        {
            ev.Add(new EngineEvent(EventIds.ClockChanged, EventLevel.Warning,
                $"System clock changed by {(kernelBoot - c.KernelBootUtc).TotalMinutes:F1} min. Deadlines use the monotonic clock and are not affected."));
            c.KernelBootUtc = kernelBoot;
        }

        if (ctx.Boot.LastHybridBootUtc is DateTime hb && hb > c.KernelBootUtc.AddMilliseconds(tol) && hb > (c.LastHybridHandledUtc ?? DateTime.MinValue))
        {
            c.LastHybridHandledUtc = hb;
            if (IsAccepted(p, BootKind.HybridBoot))
            {
                var since = (long)Math.Max(0, (ctx.UtcNow - hb).TotalMilliseconds);
                var prev = c;
                s.Cycle = c = NewCycle(kernelBoot, hb, BootKind.HybridBoot, Math.Max(0, ctx.BiasedMs - since), Math.Max(0, ctx.UnbiasedMs - since), ctx);
                c.LastHybridHandledUtc = hb;
                ev.Add(new EngineEvent(EventIds.BootValidated, EventLevel.Information,
                    $"Fast Startup boot at {hb:O} accepted by policy. Previous cycle {prev.CycleId} closed; new cycle {c.CycleId}."));
                return new BootUpdate(true, true, !ctx.Boot.Available);
            }

            ev.Add(new EngineEvent(EventIds.BootNotAccepted, EventLevel.Information,
                $"Fast Startup boot at {hb:O} does not satisfy the policy (hybrid shutdown not accepted). The cycle continues."));
        }

        var resumed = false;
        var slept = (ctx.BiasedMs - c.LastSeenBiasedMs) - (ctx.UnbiasedMs - c.LastSeenUnbiasedMs);
        if (slept > SleepDetectionMs)
        {
            resumed = true;
            ev.Add(new EngineEvent(EventIds.ResumeDetected, EventLevel.Information,
                $"Resume detected: the device was asleep, hibernated or in Fast Startup for {slept / 60000.0:F0} min. The cycle continues."));
        }

        if (ctx.Boot.LastHibernateResumeUtc is DateTime hr && hr > (c.LastHibernateHandledUtc ?? c.KernelBootUtc))
        {
            c.LastHibernateHandledUtc = hr;
            resumed = true;
        }

        Touch(c, ctx);
        return new BootUpdate(false, resumed, !ctx.Boot.Available);
    }

    internal static CycleState NewCycle(DateTime kernelBoot, DateTime validBoot, BootKind kind, long anchorBiased, long anchorUnbiased, EvaluationContext ctx)
    {
        var c = new CycleState
        {
            KernelBootUtc = kernelBoot,
            ValidBootUtc = validBoot,
            ValidBootKind = kind,
            AnchorBiasedMs = anchorBiased,
            AnchorUnbiasedMs = anchorUnbiased,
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
    }
}

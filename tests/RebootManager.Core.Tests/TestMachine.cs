using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

/// <summary>Virtual device: wall clock, monotonic counters, sessions and signals. Nothing here touches the real machine.</summary>
internal sealed class TestMachine
{
    public static readonly DateTime Start = new(2026, 3, 2, 8, 0, 0, DateTimeKind.Utc); // a Monday

    public DateTime Now { get; set; } = Start;
    public long Biased { get; set; } = 10 * 60_000;
    public long Unbiased { get; set; } = 10 * 60_000;
    public List<SessionInfo> Sessions { get; } = [new(1, "alice", true, false, false, true)];
    public ExceptionSignals Signals { get; set; } = ExceptionSignals.None;
    public PendingRestartInfo Pending { get; set; } = PendingRestartInfo.None;
    public BootObservation Boot { get; set; } = new() { PreviousShutdown = ShutdownKind.Restart };
    public TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Utc;
    public DateTime? LastLogon { get; set; }
    public bool PolicyValid { get; set; } = true;
    public bool PolicySettled { get; set; } = true;
    public bool SessionsKnown { get; set; } = true;
    public bool ShuttingDown { get; set; }

    /// <summary>Null plays a device whose state comes from version 1.0 or whose registry key is not available.</summary>
    public string? Kernel { get; set; }

    public DeviceState State { get; set; } = new();
    public RebootEngine Engine { get; set; }
    public PolicySettings Policy { get; set; }

    public TestMachine(PolicySettings policy, TimeSpan? uptime = null)
    {
        Policy = policy;
        Engine = new RebootEngine(State);
        if (uptime is TimeSpan u)
        {
            Biased = Unbiased = (long)u.TotalMilliseconds;
        }
    }

    public static PolicySettings Enforce(Func<PolicySettings, PolicySettings>? change = null)
    {
        var p = PolicySettings.Default with { AuditMode = false, ManagementMode = ManagementMode.Enforce, MandatoryRestart = true };
        return change is null ? p : change(p);
    }

    public EvaluationContext Ctx => new()
    {
        UtcNow = Now,
        BiasedMs = Biased,
        KernelSessionId = Kernel,
        UnbiasedMs = Unbiased,
        TimeZone = Zone,
        Sessions = Sessions.ToList(),
        Signals = Signals,
        Pending = Pending,
        Boot = Boot,
        LastLogonUtc = LastLogon,
        PolicyValid = PolicyValid,
        PolicySettled = PolicySettled,
        SessionsKnown = SessionsKnown,
        SystemShuttingDown = ShuttingDown,
    };

    /// <summary>Realistic history: the service observed the device from 1 h of uptime, notified at the warning threshold
    /// and the device then reached <paramref name="uptime"/> without user interaction.</summary>
    public static TestMachine WarmedUp(PolicySettings policy, TimeSpan uptime)
    {
        var m = new TestMachine(policy, TimeSpan.FromHours(1));
        m.Eval();
        var warn = TimeSpan.FromHours(policy.WarningThresholdHours);
        if (uptime > warn)
        {
            m.Advance(warn - TimeSpan.FromHours(1));
            m.Eval();
            m.Advance(uptime - warn);
        }
        else
        {
            m.Advance(uptime - TimeSpan.FromHours(1));
        }

        return m;
    }

    public static IReadOnlyDictionary<string, object> Raw(PolicySettings p) =>
        p.ToValues().Where(kv => kv.Key is not ("ActiveHoursStart" or "ActiveHoursEnd")).ToDictionary(kv => kv.Key, kv => kv.Value);

    public double UptimeHours => Biased / 3_600_000.0;

    public EngineDecision Eval() => Engine.Evaluate(Policy, Ctx);

    public void Advance(TimeSpan t, bool asleep = false)
    {
        Now += t;
        Biased += (long)t.TotalMilliseconds;
        if (!asleep)
        {
            Unbiased += (long)t.TotalMilliseconds;
        }
    }

    /// <summary>Runs evaluations as the service would (at NextEvaluation) until the condition holds.</summary>
    public EngineDecision RunUntil(Func<EngineDecision, bool> stop, TimeSpan max, Action<EngineDecision>? onEach = null)
    {
        var end = Now + max;
        var d = Eval();
        while (!stop(d))
        {
            onEach?.Invoke(d);
            if (Now >= end)
            {
                throw new Xunit.Sdk.XunitException($"Condition not reached in {max}; last state {d.State} at {UptimeHours:F2} h.");
            }

            Advance(d.NextEvaluation);
            d = Eval();
        }

        return d;
    }

    public void Reboot(ShutdownKind kind, TimeSpan offline)
    {
        Now += offline;
        Biased = Unbiased = 30_000;
        Boot = new BootObservation { PreviousShutdown = kind };
        Kernel = Kernel is null ? null : Guid.NewGuid().ToString();
    }

    public void HybridBoot(TimeSpan offline)
    {
        Advance(offline, asleep: true);
        Boot = Boot with { LastHybridBootUtc = Now.AddSeconds(-20) };
    }

    /// <summary>Simulates the service being restarted: new engine instance over the persisted state.</summary>
    public void RestartService(string dir)
    {
        var store = new StateStore(dir);
        store.Save(State);
        State = store.Load().State!;
        Engine = new RebootEngine(State);
    }
}

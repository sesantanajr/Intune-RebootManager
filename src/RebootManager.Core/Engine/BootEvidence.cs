namespace RebootManager.Core.Engine;

/// <summary>Events of the System log that tell how Windows stopped and started. Only the last kind contains localized text.</summary>
public enum BootRecordKind
{
    /// <summary>Microsoft-Windows-Kernel-General 12: a kernel started.</summary>
    KernelStart,

    /// <summary>Microsoft-Windows-Kernel-Boot 27: 0 = full boot, 1 = Fast Startup, 2 = resume from hibernation.</summary>
    KernelBootType,

    /// <summary>Microsoft-Windows-Kernel-Power 41 or EventLog 6008, written by the kernel that starts after a power loss or a crash.</summary>
    UnexpectedShutdown,

    /// <summary>Microsoft-Windows-Kernel-Power 109: the kernel started a shutdown. The value is a POWER_ACTION number.</summary>
    ShutdownTransition,

    /// <summary>User32 1074: a process requested a shutdown. The text is the localized shutdown type.</summary>
    ShutdownRequested,
}

public readonly record struct BootRecord(BootRecordKind Kind, DateTime Utc, int Value = 0, string Text = "");

/// <summary>Finds out how the previous kernel stopped and which Fast Startup boots and hibernation resumes the running one had.
/// The position of the records decides, not their time, because the clock may have been corrected in between.</summary>
public static class BootEvidence
{
    private const int PowerActionShutdown = 4;
    private const int PowerActionRestart = 5;
    private const int PowerActionPowerOff = 6;

    private static readonly string[] RestartWords = ["restart", "reiniciar", "reinício", "reinicio", "neustart", "neu starten", "redémarr", "redemarr", "riavvi", "herstarten"];
    private static readonly string[] PowerOffWords = ["power off", "shutdown", "shut down", "deslig", "apagar", "apagado", "ausschalten", "herunterfahren", "arrêt", "spegn", "arrest", "uitschakelen", "afsluiten"];

    /// <param name="newestFirst">Read only as far as needed: up to the start of the kernel before the running one.</param>
    /// <param name="kernelBootUtc">Used only when the log no longer contains the start of the running kernel.</param>
    public static BootObservation Classify(IEnumerable<BootRecord> newestFirst, DateTime kernelBootUtc)
    {
        var current = new List<BootRecord>();
        var previous = new List<BootRecord>();
        var starts = 0;
        foreach (var r in newestFirst)
        {
            if (r.Kind == BootRecordKind.KernelStart)
            {
                if (++starts == 2)
                {
                    break;
                }

                continue;
            }

            (starts == 0 ? current : previous).Add(r);
        }

        if (starts == 0)
        {
            var boundary = kernelBootUtc.AddMinutes(-2);
            previous = current.FindAll(r => r.Utc < boundary);
            current = current.FindAll(r => r.Utc >= boundary);
        }

        return new BootObservation
        {
            PreviousShutdown = current.Exists(r => r.Kind == BootRecordKind.UnexpectedShutdown) ? ShutdownKind.Unexpected : LastShutdown(previous),
            LastHybridBootUtc = LastBoot(current, 1),
            LastHibernateResumeUtc = LastBoot(current, 2),
        };
    }

    private static DateTime? LastBoot(List<BootRecord> records, int type)
    {
        var i = records.FindIndex(r => r.Kind == BootRecordKind.KernelBootType && r.Value == type);
        return i < 0 ? null : records[i].Utc;
    }

    private static ShutdownKind LastShutdown(List<BootRecord> previous)
    {
        var kernel = previous.FindIndex(r => r.Kind == BootRecordKind.ShutdownTransition);
        if (kernel >= 0)
        {
            return previous[kernel].Value switch
            {
                PowerActionRestart => ShutdownKind.Restart,
                PowerActionShutdown or PowerActionPowerOff => ShutdownKind.PowerOff,
                _ => ShutdownKind.Unknown,
            };
        }

        var request = previous.FindIndex(r => r.Kind == BootRecordKind.ShutdownRequested);
        if (request < 0)
        {
            return ShutdownKind.Unknown;
        }

        var text = previous[request].Text.ToLowerInvariant();
        return RestartWords.Any(text.Contains) ? ShutdownKind.Restart
            : PowerOffWords.Any(text.Contains) ? ShutdownKind.PowerOff
            : ShutdownKind.Unknown;
    }
}

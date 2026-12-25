using RebootManager.Core.Engine;
using static RebootManager.Core.Engine.BootRecordKind;

namespace RebootManager.Core.Tests;

/// <summary>The first sequence is the System log of a real Windows 11 in Portuguese, newest record first.</summary>
public sealed class BootEvidenceTests
{
    private static readonly DateTime Boot = new(2026, 12, 17, 15, 5, 57, DateTimeKind.Utc);

    private static BootRecord At(int minutes, BootRecordKind kind, int value = 0, string text = "") => new(kind, Boot.AddMinutes(minutes), value, text);

    [Fact]
    public void Real_log_shut_down_from_the_sign_in_screen_and_then_used_with_fast_startup()
    {
        var o = BootEvidence.Classify(
        [
            At(6135, KernelBootType, 1),                          // turned on after a Fast Startup shutdown
            At(4778, ShutdownRequested, 0, "Desligado"),          // that shutdown, in the running kernel
            At(0, KernelBootType, 0),
            At(0, KernelStart),                                   // <- the running kernel
            At(-234, ShutdownTransition, 4),
            At(-234, ShutdownRequested, 0, "Desligar o sistema"),
            At(-235, KernelBootType, 0),
            At(-235, KernelStart),
            At(-235, ShutdownTransition, 5),
            At(-236, ShutdownRequested, 0, "reiniciar"),
        ], Boot);

        Assert.True(o.Available);
        Assert.Equal(ShutdownKind.PowerOff, o.PreviousShutdown);
        Assert.Equal(Boot.AddMinutes(6135), o.LastHybridBootUtc);
        Assert.Null(o.LastHibernateResumeUtc);
    }

    [Theory]
    [InlineData(4, ShutdownKind.PowerOff)]
    [InlineData(5, ShutdownKind.Restart)]
    [InlineData(6, ShutdownKind.PowerOff)]
    [InlineData(0, ShutdownKind.Unknown)]
    public void Kernel_power_action_decides_whatever_the_text_says(int action, ShutdownKind expected) =>
        Assert.Equal(expected, BootEvidence.Classify([At(0, KernelStart), At(-1, ShutdownTransition, action), At(-2, ShutdownRequested, 0, "?"), At(-90, KernelStart)], Boot).PreviousShutdown);

    [Fact]
    public void Shutdown_of_an_older_kernel_does_not_describe_the_last_one()
    {
        var o = BootEvidence.Classify([At(0, KernelStart), At(-90, KernelStart), At(-91, ShutdownTransition, 5), At(-92, ShutdownRequested, 0, "restart")], Boot);

        Assert.Equal(ShutdownKind.Unknown, o.PreviousShutdown);
    }

    [Fact]
    public void Power_loss_or_crash_is_unexpected()
    {
        Assert.Equal(ShutdownKind.Unexpected, BootEvidence.Classify([At(1, UnexpectedShutdown), At(0, KernelStart), At(-9, ShutdownRequested, 0, "restart"), At(-90, KernelStart)], Boot).PreviousShutdown);
        // reported by an older kernel: not about the last shutdown
        Assert.Equal(ShutdownKind.Restart, BootEvidence.Classify([At(0, KernelStart), At(-1, ShutdownTransition, 5), At(-89, UnexpectedShutdown), At(-90, KernelStart)], Boot).PreviousShutdown);
    }

    [Theory]
    [InlineData("restart", ShutdownKind.Restart)]
    [InlineData("reiniciar", ShutdownKind.Restart)]
    [InlineData("Neustart", ShutdownKind.Restart)]
    [InlineData("power off", ShutdownKind.PowerOff)]
    [InlineData("shutdown", ShutdownKind.PowerOff)]
    [InlineData("Desligado", ShutdownKind.PowerOff)]
    [InlineData("Desligar o sistema", ShutdownKind.PowerOff)]
    [InlineData("電源オフ", ShutdownKind.Unknown)]
    public void Text_is_used_only_when_the_kernel_did_not_record_the_action(string text, ShutdownKind expected) =>
        Assert.Equal(expected, BootEvidence.Classify([At(0, KernelStart), At(-1, ShutdownRequested, 0, text), At(-90, KernelStart)], Boot).PreviousShutdown);

    [Fact]
    public void Cleared_log_uses_the_boot_time_as_the_boundary()
    {
        var o = BootEvidence.Classify([At(500, KernelBootType, 2), At(300, KernelBootType, 1), At(100, KernelBootType, 1), At(-200, KernelBootType, 1), At(-201, ShutdownTransition, 5)], Boot);

        Assert.Equal(Boot.AddMinutes(500), o.LastHibernateResumeUtc);
        Assert.Equal(Boot.AddMinutes(300), o.LastHybridBootUtc);
        Assert.Equal(ShutdownKind.Restart, o.PreviousShutdown);

        // What an older kernel left behind says nothing about the running one.
        o = BootEvidence.Classify([At(-200, KernelBootType, 1), At(-201, UnexpectedShutdown), At(-202, ShutdownTransition, 5)], Boot);
        Assert.Null(o.LastHybridBootUtc);
        Assert.Equal(ShutdownKind.Restart, o.PreviousShutdown);
    }

    [Fact]
    public void Order_of_the_records_counts_and_not_their_time()
    {
        // The clock was years behind when the device started and was corrected later.
        var o = BootEvidence.Classify(
        [
            new BootRecord(KernelBootType, Boot.AddHours(5), 1), new BootRecord(KernelStart, Boot.AddYears(-6)),
            new BootRecord(ShutdownTransition, Boot.AddHours(-1), 5), new BootRecord(KernelStart, Boot.AddDays(-3)),
        ], Boot);

        Assert.Equal(ShutdownKind.Restart, o.PreviousShutdown);
        Assert.Equal(Boot.AddHours(5), o.LastHybridBootUtc);
    }

    [Fact]
    public void Empty_log_is_available_and_unknown()
    {
        var o = BootEvidence.Classify([], Boot);

        Assert.True(o.Available);
        Assert.Equal(ShutdownKind.Unknown, o.PreviousShutdown);
        Assert.Null(o.LastHybridBootUtc);
    }
}

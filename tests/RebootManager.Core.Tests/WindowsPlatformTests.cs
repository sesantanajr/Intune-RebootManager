using Microsoft.Win32;
using RebootManager.Core.Engine;
using RebootManager.Service.Platform;

namespace RebootManager.Core.Tests;

/// <summary>These run against the Windows of the computer that builds the product.</summary>
public sealed class WindowsPlatformTests
{
    private static DateTime KernelBoot => DateTime.UtcNow - TimeSpan.FromMilliseconds(SystemClock.BiasedMs);

    [Fact]
    public void Boot_events_of_this_computer_can_be_read()
    {
        var problems = new List<string>();

        var o = new BootInspector(problems.Add).Observe(KernelBoot);

        Assert.True(o.Available, string.Join("; ", problems));
        Assert.True(o.LastHybridBootUtc is null || o.LastHybridBootUtc <= DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public void Unreadable_log_makes_the_boot_information_unavailable()
    {
        var problems = new List<string>();

        var o = new BootInspector(problems.Add, "RebootManager-No-Such-Log").Observe(KernelBoot);

        Assert.False(o.Available);
        Assert.Single(problems);
    }

    [Fact]
    public void Kernel_identity_stays_the_same_until_its_key_disappears()
    {
        var path = @"Software\RebootManager.Tests\" + Guid.NewGuid().ToString("N");
        try
        {
            var first = KernelSession.ReadOrCreate(Registry.CurrentUser, path);

            Assert.True(Guid.TryParse(first, out _));
            Assert.Equal(first, KernelSession.ReadOrCreate(Registry.CurrentUser, path));

            // Windows only lets a volatile key have volatile children, which proves that this one disappears with the kernel ...
            Assert.Throws<IOException>(() => Registry.CurrentUser.CreateSubKey(path + @"\KernelSession\Permanent"));
            // ... and that the product key above it does not.
            Registry.CurrentUser.CreateSubKey(path + @"\Permanent")!.Dispose();

            Registry.CurrentUser.DeleteSubKeyTree(path);
            Assert.NotEqual(first, KernelSession.ReadOrCreate(Registry.CurrentUser, path));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\RebootManager.Tests", throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Windows_installer_is_busy_only_while_its_mutex_is_owned()
    {
        var name = @"Local\RebootManager.Tests." + Guid.NewGuid().ToString("N");
        Assert.False(HostSignals.IsMutexOwned(name));

        using var installer = new Mutex(false, name);
        Assert.False(HostSignals.IsMutexOwned(name)); // it exists, as it does after any installation, but nobody owns it

        using var owned = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var transaction = new Thread(() =>
        {
            installer.WaitOne();
            owned.Set();
            release.Wait();
            installer.ReleaseMutex();
        });
        transaction.Start();
        owned.Wait();
        Assert.True(HostSignals.IsMutexOwned(name));
        release.Set();
        transaction.Join();
        Assert.False(HostSignals.IsMutexOwned(name));
    }
}

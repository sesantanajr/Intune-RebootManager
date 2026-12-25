using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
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
    public void Policy_written_while_the_last_change_is_handled_is_noticed_too()
    {
        var path = @"Software\RebootManager.Tests\" + Guid.NewGuid().ToString("N");
        try
        {
            using var policy = Registry.CurrentUser.CreateSubKey(path)!;
            using var changes = new BlockingCollection<int>();
            var seen = 0;
            using var watcher = new PolicyChangeWatcher(() =>
            {
                if (++seen == 1)
                {
                    policy.SetValue("MaximumUptimeHours", 336); // the rest of the policy arrives at this moment
                }

                changes.Add(seen);
            }, _ => { }, () => Registry.CurrentUser.OpenSubKey(path), TimeSpan.FromMilliseconds(50));
            watcher.Start();

            var clock = Stopwatch.StartNew();
            while (seen == 0 && clock.Elapsed < TimeSpan.FromSeconds(10))
            {
                policy.SetValue("ManagementMode", (int)clock.ElapsedMilliseconds); // until the watcher has begun
                Thread.Sleep(200);
            }

            Assert.True(changes.TryTake(out _, 5_000), "the first change was not noticed");
            Assert.True(changes.TryTake(out _, 5_000), "the change during the first notification was not noticed");
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\RebootManager.Tests", throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Everybody_who_is_signed_in_is_known()
    {
        var list = WtsSessions.Enumerate();

        Assert.True(list.Complete);
        Assert.All(list.Sessions, s => Assert.NotEqual("", s.UserName));
        Assert.Null(WtsSessions.UserName(int.MaxValue)); // an answer that Windows does not give is not "nobody"
        Assert.False(WtsSessions.ShowMessage(int.MaxValue, "Reboot Manager", "Test", TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Pending_restarts_are_found_without_the_windows_update_agent()
    {
        var problems = new List<string>();

        var found = PendingRestartDetector.Detect(problems.Add, () => throw new FileNotFoundException("wuapi.dll"));

        Assert.DoesNotContain("WindowsUpdateAgent", found.Sources);
        Assert.Equal(found.Required, found.Known); // another sign is certain, no sign is not
        Assert.Contains("wuapi.dll", Assert.Single(problems));
        Assert.Contains("WindowsUpdateAgent", PendingRestartDetector.Detect(problems.Add, () => true).Sources);
        Assert.True(PendingRestartDetector.Detect(problems.Add, () => false).Known);
    }

    [Fact]
    public void Data_folders_that_were_deleted_come_back_closed_to_users()
    {
        var temp = Path.Combine(Path.GetTempPath(), "rm-data-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            // The same list as in production, plus an entry for the account that runs the test, which may not be elevated.
            var me = WindowsIdentity.GetCurrent().User!;
            var plan = DataFolders.Plan(Path.Combine(temp, "Vendor", "Product"));
            DataFolders.Create(plan.Select(f => (f.Path, f.Sddl + $"(A;OICI;FA;;;{me})")));

            Assert.Equal(["", "Assets", "Cache", "Diagnostics", "Logs", "State"], plan.Skip(1).Select(f => f.Path.Substring(plan[1].Path.Length).TrimStart('\\')).OrderBy(x => x));
            foreach (var (path, _) in plan)
            {
                var rules = Directory.GetAccessControl(path).GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Where(r => !r.IdentityReference.Equals(me)).ToList();
                var name = Path.GetFileName(path);
                if (path == plan[0].Path)
                {
                    // What the folder of the publisher passes on to other products is as in ProgramData; the folder itself is closed.
                    rules.RemoveAll(r => r.PropagationFlags.HasFlag(PropagationFlags.InheritOnly));
                }

                foreach (var admin in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
                {
                    Assert.Contains(rules, r => r.IdentityReference.Equals(new SecurityIdentifier(admin, null)) && r.FileSystemRights == FileSystemRights.FullControl);
                }

                var users = rules.Where(r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null))).ToList();
                Assert.Equal(name is not ("State" or "Logs" or "Diagnostics"), users.Count > 0);
                Assert.All(users, r => Assert.Equal(FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, r.FileSystemRights));
                Assert.Equal(rules.Count - users.Count, rules.Count(r => r.FileSystemRights == FileSystemRights.FullControl)); // nobody else
            }

            File.WriteAllText(Path.Combine(plan[1].Path, "State", "state.json"), "kept");
            DataFolders.Create(plan); // folders that exist are not touched
            Assert.Equal("kept", File.ReadAllText(Path.Combine(plan[1].Path, "State", "state.json")));
        }
        finally
        {
            Directory.Delete(temp, true);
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

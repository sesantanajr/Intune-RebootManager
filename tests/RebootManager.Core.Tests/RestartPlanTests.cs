using RebootManager.Core.Engine;

namespace RebootManager.Core.Tests;

/// <summary>The fake answers what Windows Server 2025 (x64) and Windows 11 (ARM64) answered to the same calls made as SYSTEM.</summary>
public sealed class RestartPlanTests
{
    private sealed class FakeWindows(int users)
    {
        public List<RestartStep> Calls { get; } = [];
        public bool RejectsOptions { get; init; }
        public int Always { get; init; }

        public int Call(RestartStep s)
        {
            Calls.Add(s);
            if (Always != 0)
            {
                return Always;
            }

            var others = s.Caller == RestartCaller.Service ? users : users - 1;
            return s.Api == RestartApi.InitiateShutdown && !s.Force && others > 0 ? WindowsError.ShutdownUsersLoggedOn
                : RejectsOptions && (s.InstallUpdates || s.ReopenApps) ? WindowsError.InvalidParameter
                : 0;
        }
    }

    private static RestartRequest Request(bool force = false, bool updates = true, bool reopen = true) => new(Guid.NewGuid(), false, force, updates, "Deadline", reopen);

    [Fact]
    public void Service_alone_cannot_restart_gracefully_with_a_user_signed_in()
    {
        // The defect of version 1.0: this was its only call.
        Assert.Equal(1191, new FakeWindows(users: 1).Call(new RestartStep(RestartCaller.Service, RestartApi.InitiateShutdown, false, true, false)));
    }

    [Fact]
    public void Signed_in_user_restarts_on_their_own_behalf_with_updates_and_reopened_apps()
    {
        var windows = new FakeWindows(users: 1);

        var o = RestartPlan.Execute(Request(), userSignedIn: true, windows.Call);

        Assert.True(o.Accepted);
        Assert.Equal(new RestartStep(RestartCaller.SignedInUser, RestartApi.InitiateShutdown, Force: false, InstallUpdates: true, ReopenApps: true), Assert.Single(windows.Calls));
    }

    [Fact]
    public void Several_signed_in_users_are_still_restarted_without_force()
    {
        var windows = new FakeWindows(users: 3);

        var o = RestartPlan.Execute(Request(), userSignedIn: true, windows.Call);

        Assert.True(o.Accepted);
        Assert.Equal(new RestartStep(RestartCaller.Service, RestartApi.InitiateSystemShutdown, false, false, false), windows.Calls.Last());
        Assert.Contains("1191", o.Trace);
    }

    [Fact]
    public void Nobody_signed_in_is_restarted_by_the_service()
    {
        var windows = new FakeWindows(users: 0);

        Assert.True(RestartPlan.Execute(Request(), userSignedIn: false, windows.Call).Accepted);
        Assert.Equal(new RestartStep(RestartCaller.Service, RestartApi.InitiateShutdown, false, true, false), Assert.Single(windows.Calls));
    }

    [Fact]
    public void Forced_restart_is_made_by_the_service_for_every_session()
    {
        var windows = new FakeWindows(users: 2);

        Assert.True(RestartPlan.Execute(Request(force: true), userSignedIn: true, windows.Call).Accepted);
        Assert.Equal(new RestartStep(RestartCaller.Service, RestartApi.InitiateShutdown, true, true, true), Assert.Single(windows.Calls));
    }

    [Fact]
    public void Options_that_windows_rejects_are_dropped()
    {
        var windows = new FakeWindows(users: 1) { RejectsOptions = true };

        var o = RestartPlan.Execute(Request(), userSignedIn: true, windows.Call);

        Assert.True(o.Accepted);
        Assert.Equal(2, windows.Calls.Count);
        Assert.Equal(new RestartStep(RestartCaller.SignedInUser, RestartApi.InitiateShutdown, false, false, false), windows.Calls[1]);
    }

    [Theory]
    [InlineData(WindowsError.ShutdownInProgress, true)]
    [InlineData(WindowsError.ShutdownIsScheduled, false)] // it may be days away
    public void Shutdown_of_something_else_is_left_alone_and_counts_only_when_it_has_begun(int code, bool begun)
    {
        var windows = new FakeWindows(users: 1) { Always = code };

        var o = RestartPlan.Execute(Request(), userSignedIn: true, windows.Call);

        Assert.Equal(begun, o.Accepted);
        Assert.Equal(begun, o.AlreadyUnderWay);
        Assert.Equal(code, o.Error);
        Assert.Single(windows.Calls);
    }

    [Fact]
    public void Every_refusal_is_reported_with_its_code()
    {
        var o = RestartPlan.Execute(Request(), userSignedIn: true, new FakeWindows(users: 1) { Always = WindowsError.AccessDenied }.Call);

        Assert.False(o.Accepted);
        Assert.Equal(WindowsError.AccessDenied, o.Error);
        Assert.Contains("InitiateShutdown", o.Trace);
        Assert.Contains("InitiateSystemShutdown", o.Trace);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Applications_are_never_forced_unless_the_policy_says_so(int users)
    {
        foreach (var answer in new[] { 0, WindowsError.AccessDenied, WindowsError.InvalidParameter, WindowsError.NotReady })
        {
            var windows = new FakeWindows(users) { Always = answer, RejectsOptions = true };
            RestartPlan.Execute(Request(force: false), users > 0, windows.Call);
            Assert.All(windows.Calls, c => Assert.False(c.Force));
        }
    }
}

namespace RebootManager.Core.Engine;

/// <summary>Windows error codes that decide how a restart request continues.</summary>
public static class WindowsError
{
    public const int AccessDenied = 5;
    public const int NotReady = 21;
    public const int InvalidParameter = 87;
    public const int ShutdownInProgress = 1115;
    public const int ShutdownIsScheduled = 1190;
    public const int ShutdownUsersLoggedOn = 1191;
}

public enum RestartCaller
{
    /// <summary>LocalSystem, in session 0.</summary>
    Service,

    /// <summary>The service with the identity of the user in front of the device.</summary>
    SignedInUser,
}

public enum RestartApi
{
    InitiateShutdown,
    InitiateSystemShutdown,
}

/// <summary>One call to Windows.</summary>
public sealed record RestartStep(RestartCaller Caller, RestartApi Api, bool Force, bool InstallUpdates, bool ReopenApps, bool ReplaceScheduledShutdown = false)
{
    public override string ToString() =>
        $"{Api} as {(Caller == RestartCaller.Service ? "service" : "signed-in user")}{(Force ? ", force apps" : "")}{(InstallUpdates ? ", install updates" : "")}{(ReopenApps ? ", reopen apps" : "")}{(ReplaceScheduledShutdown ? ", replace the scheduled shutdown" : "")}";
}

/// <param name="Accepted">Windows is shutting down: because of this request, or of one it had already received.</param>
/// <param name="Error">Last Windows error code, 0 when the request was accepted.</param>
/// <param name="AlreadyUnderWay">Something else had already started the shutdown, and it was left alone.</param>
/// <param name="Trace">Every call with its answer, for the log.</param>
public sealed record RestartOutcome(bool Accepted, int Error, bool AlreadyUnderWay, string Trace);

/// <summary>Order in which the restart functions of Windows are tried. InitiateShutdown refuses a graceful restart (error 1191) when
/// somebody other than the caller is signed in, and a service is always "other" than the user. So the graceful request is made on
/// behalf of the signed-in user, which lets applications ask about unsaved work, and InitiateSystemShutdownEx, which accepts a service
/// as the caller but no options, is the last resort. Applications are only forced to close when the request says so. A shutdown that
/// somebody scheduled for later (error 1190) is not a restart: it may be a year away. The request counts as refused, or takes the place of
/// that shutdown when it says so. Windows refuses only the service this way: the only signed-in user may always restart.</summary>
public static class RestartPlan
{
    public static RestartOutcome Execute(RestartRequest request, bool userSignedIn, Func<RestartStep, int> call)
    {
        var trace = new List<string>();
        var step = new RestartStep(request.ForceApplications || !userSignedIn ? RestartCaller.Service : RestartCaller.SignedInUser,
            RestartApi.InitiateShutdown, request.ForceApplications, request.InstallUpdates, request.ReopenApps && userSignedIn);

        var error = Try(step);
        if (error == WindowsError.InvalidParameter && (step.InstallUpdates || step.ReopenApps))
        {
            step = step with { InstallUpdates = false, ReopenApps = false };
            error = Try(step);
        }

        if (error == WindowsError.ShutdownIsScheduled && request.ReplaceScheduledShutdown)
        {
            error = Try(step with { ReplaceScheduledShutdown = true });
        }

        if (error is not (0 or WindowsError.ShutdownInProgress or WindowsError.ShutdownIsScheduled))
        {
            error = Try(new RestartStep(RestartCaller.Service, RestartApi.InitiateSystemShutdown, request.ForceApplications, false, false));
        }

        return new RestartOutcome(error is 0 or WindowsError.ShutdownInProgress, error, error == WindowsError.ShutdownInProgress, string.Join("; ", trace));

        int Try(RestartStep next)
        {
            var code = call(next);
            trace.Add($"{next}: {(code == 0 ? "accepted" : "error " + code)}");
            return code;
        }
    }
}

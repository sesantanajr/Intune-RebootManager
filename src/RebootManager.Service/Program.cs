using System.Security.Principal;
using System.ServiceProcess;
using RebootManager.Core.Platform;

namespace RebootManager.Service;

internal static class Program
{
    /// <summary>The service only runs under LocalSystem, started by the service control manager. Any other start is refused so that
    /// the restart logic and the pipe are never hosted in a user session.</summary>
    private static int Main()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (Environment.UserInteractive || !identity.IsSystem)
        {
            Console.Error.WriteLine($"{ProductPaths.ServiceExeName} runs only as the '{ProductPaths.ServiceName}' Windows service. Use {ProductPaths.DiagnosticsExeName} for status and simulations.");
            return 2;
        }

        using var service = new RebootService();
        ServiceBase.Run(service);
        return service.ExitCode;
    }
}

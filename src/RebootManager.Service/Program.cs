using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using RebootManager.Core.Platform;
using RebootManager.Service;

// The service only runs as a Windows service under LocalSystem. Interactive runs are refused so the restart logic and the pipe are
// never hosted in a user session; use RebootManager.Diagnostics.exe for simulations and status.
if (!WindowsServiceHelpers.IsWindowsService())
{
    Console.Error.WriteLine($"{ProductPaths.ServiceExeName} runs only as the '{ProductPaths.ServiceName}' Windows service. Use {ProductPaths.DiagnosticsExeName} for status and simulations.");
    return 2;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.Logging.ClearProviders();
builder.Services.AddWindowsService(o => o.ServiceName = ProductPaths.ServiceName);
builder.Services.AddSingleton<RebootWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<RebootWorker>());
builder.Services.AddSingleton<IHostLifetime, SessionAwareServiceLifetime>();
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(15));
await builder.Build().RunAsync().ConfigureAwait(false);
return 0;

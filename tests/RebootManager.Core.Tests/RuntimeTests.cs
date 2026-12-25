using System.Diagnostics;
using RebootManager.Core.Branding;
using RebootManager.Core.Policy;
using RebootManager.IPC;
using RebootManager.UI;

namespace RebootManager.Core.Tests;

/// <summary>Tests that measure or need the whole process: they run alone, after the others.</summary>
[CollectionDefinition(nameof(SerialTests), DisableParallelization = true)]
public sealed class SerialTests;

/// <summary>Behaviors in which .NET Framework is stricter than current .NET and that the compiler does not point out.</summary>
[Collection(nameof(SerialTests))]
public sealed class RuntimeTests
{
    [Theory]
    [InlineData("C:\\Brand\\logo<1>.png")]
    [InlineData("C:\\Brand\\lo\"go.png")]
    [InlineData("C:\\Brand\\a|b.png")]
    [InlineData("C:\\Brand\\tab\there.png")]
    [InlineData("\\\\server\\share\\a*b?.png")]
    public void Path_with_characters_windows_does_not_allow_is_invalid_and_does_not_throw(string text)
    {
        var result = PolicyLoader.Load(new Dictionary<string, object> { ["LogoPath"] = text });

        Assert.Contains(result.Issues, i => i.ToString().Contains("LogoPath"));
        Assert.False(ResourceLocation.Parse(text).IsValid);
    }

    [Fact]
    public void Notification_area_tooltip_of_any_length_is_accepted()
    {
        using var icon = new System.Windows.Forms.NotifyIcon();

        icon.Text = TrayIcon.Tooltip(new string('x', 300));

        Assert.EndsWith("…", icon.Text);
    }

    [Fact]
    public void Damaged_icon_is_replaced_by_the_one_of_the_program()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ico");
        try
        {
            // One picture of 16 x 16 pixels and 40 bytes that starts at byte 22 and is not a picture.
            File.WriteAllBytes(file, [0, 0, 1, 0, 1, 0, 16, 16, 0, 0, 1, 0, 32, 0, 40, 0, 0, 0, 22, 0, 0, 0, .. Enumerable.Repeat((byte)0xFF, 40)]);

            Assert.Null(TrayIcon.LoadIcon(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Client_gives_up_quickly_and_without_spinning_when_there_is_no_service()
    {
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var sw = Stopwatch.StartNew();

        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            PipeClient.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus }, TimeSpan.FromSeconds(1), CancellationToken.None, "J365RM.Test.None"));

        Assert.True(PipeClient.IsConnectionFailure(ex), ex.ToString());
        Assert.InRange(sw.Elapsed.TotalSeconds, 1, 30); // 5 when the computer is not busy
        Assert.True(Process.GetCurrentProcess().TotalProcessorTime - cpu < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Client_gives_up_when_every_pipe_instance_is_busy()
    {
        var name = "J365RM.Test." + Guid.NewGuid().ToString("N");
        using var only = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.InOut, 1);
        using var holder = new System.IO.Pipes.NamedPipeClientStream(".", name);
        holder.Connect(30_000);

        var call = PipeClient.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus }, TimeSpan.FromSeconds(1), CancellationToken.None, name);

        Assert.Same(call, await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(40))));
        Assert.True(PipeClient.IsConnectionFailure(call.Exception?.InnerException ?? new InvalidOperationException("cancelled: " + call.Status)) || call.IsCanceled);
    }
}

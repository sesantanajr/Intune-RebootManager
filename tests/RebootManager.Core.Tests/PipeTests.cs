using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using RebootManager.IPC;

namespace RebootManager.Core.Tests;

/// <summary>Real named pipes, in process. The server normally runs as LocalSystem; here the current user plays that role.</summary>
public sealed class PipeTests
{
    private static readonly int OwnSession = Process.GetCurrentProcess().SessionId;

    [Fact]
    public async Task Request_reaches_the_handler_with_the_identity_taken_from_the_pipe()
    {
        ClientIdentity? seen = null;
        await using var host = Host.Start((r, who) =>
        {
            seen = who;
            return new IpcResponse { RequestId = r.RequestId, Ok = true, Code = "Accepted" };
        });

        var response = await host.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus });

        Assert.True(response.Ok);
        Assert.NotNull(seen);
        Assert.Equal(Process.GetCurrentProcess().Id, seen.ProcessId);
        Assert.Equal(OwnSession, seen.SessionId);
        Assert.Equal(WindowsIdentity.GetCurrent().User!.Value, seen.UserSid);
        Assert.False(seen.IsSystem);
    }

    [Fact]
    public async Task Server_does_not_share_a_name_that_somebody_else_owns_and_takes_it_when_it_is_free()
    {
        var name = Host.NewName();
        using var squatter = new NamedPipeServerStream(name, PipeDirection.InOut, 10, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var host = Host.Start((r, _) => new IpcResponse { RequestId = r.RequestId, Ok = true }, name: name);

        await host.WaitForLogAsync("could not be created");
        squatter.Dispose();

        Assert.True((await host.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok);
    }

    [Fact]
    public async Task Client_that_never_writes_is_disconnected_and_the_server_keeps_answering()
    {
        await using var host = Host.Start((r, _) => new IpcResponse { RequestId = r.RequestId, Ok = true }, ioTimeout: TimeSpan.FromSeconds(2));
        using var silent = host.Connect();

        var closed = await ReadsEndOfStreamAsync(silent);

        Assert.True(closed);
        Assert.True((await host.SendWithRetryAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok); // on a very busy computer a request can take longer than 2 s, too
    }

    [Fact]
    public async Task Oversized_frame_is_refused_and_the_server_keeps_answering()
    {
        await using var host = Host.Start((r, _) => new IpcResponse { RequestId = r.RequestId, Ok = true });
        using var bad = host.Connect();
        var header = BitConverter.GetBytes(IpcProtocol.MaxMessageBytes + 1);
        await bad.WriteAsync(header, 0, header.Length);

        Assert.True(await ReadsEndOfStreamAsync(bad));
        Assert.True((await host.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok);
    }

    [Fact]
    public async Task One_session_cannot_hold_more_connections_than_its_share()
    {
        await using var host = Host.Start((r, _) => new IpcResponse { RequestId = r.RequestId, Ok = true }, maxPerSession: 2);
        using var first = host.Connect();
        using var second = host.Connect();
        using var third = host.Connect();

        Assert.True(await ReadsEndOfStreamAsync(third));
        await host.WaitForLogAsync("too many connections");
        first.Dispose();
        second.Dispose();
        Assert.True((await host.SendWithRetryAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok);
    }

    [Fact]
    public async Task Handler_failure_closes_only_that_connection()
    {
        var calls = 0;
        await using var host = Host.Start((r, _) => ++calls == 1 ? throw new InvalidOperationException("boom") : new IpcResponse { RequestId = r.RequestId, Ok = true });

        await Assert.ThrowsAnyAsync<IOException>(() => host.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus }));

        await host.WaitForLogAsync("boom");
        Assert.True((await host.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok);
    }

    [Fact]
    public async Task Name_is_never_free_while_clients_come_and_go()
    {
        await using var host = Host.Start((r, _) => new IpcResponse { RequestId = r.RequestId, Ok = true }, rateLimit: 10_000);
        Assert.True((await host.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok);
        using var end = new CancellationTokenSource();
        var refused = 0;
        var taken = false;
        var other = new Thread(() =>
        {
            while (!end.IsCancellationRequested && !taken)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(host.Name, PipeDirection.InOut, 1); // only succeeds as the owner of the name
                    taken = true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    refused++;
                }
            }
        });
        other.Start();

        for (var i = 0; i < 200 && !taken; i++)
        {
            Assert.True((await host.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok);
        }

        var clock = Stopwatch.StartNew();
        while (!taken && clock.Elapsed < TimeSpan.FromSeconds(3))
        {
            CreateFileW(@"\\.\pipe\" + host.Name, 0xC000_0000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero).Dispose(); // gone at once
        }

        end.Cancel();
        other.Join();
        Assert.False(taken);
        Assert.InRange(refused, 1, int.MaxValue);
    }

    [Fact]
    public async Task Clients_that_are_gone_before_they_are_accepted_do_not_stop_the_server()
    {
        await using var host = Host.Start((r, _) => new IpcResponse { RequestId = r.RequestId, Ok = true }, retryDelay: TimeSpan.FromSeconds(30)); // as in the service
        Assert.True((await host.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok);
        var clock = Stopwatch.StartNew();
        var flood = Enumerable.Range(0, 4).Select(_ => new Thread(() =>
        {
            while (clock.Elapsed < TimeSpan.FromSeconds(3))
            {
                CreateFileW(@"\\.\pipe\" + host.Name, 0xC000_0000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero).Dispose();
            }
        })).ToList();

        flood.ForEach(t => t.Start());
        flood.ForEach(t => t.Join());

        Assert.True((await host.SendWithRetryAsync(new IpcRequest { Command = IpcCommand.GetStatus })).Ok);
        Assert.DoesNotContain(host.Log, l => l.Contains("could not be created"));
    }

    [Fact]
    public async Task Client_refuses_a_server_that_is_not_the_service_session()
    {
        await using var host = Host.Start((r, _) => new IpcResponse { RequestId = r.RequestId, Ok = true });

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            PipeClient.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus }, TimeSpan.FromSeconds(5), CancellationToken.None, host.Name));
    }

    [Fact]
    public async Task Client_gives_up_when_the_server_does_not_answer()
    {
        using var release = new ManualResetEventSlim();
        await using var host = Host.Start((r, _) =>
        {
            release.Wait(TimeSpan.FromMinutes(1));
            return new IpcResponse { RequestId = r.RequestId, Ok = true };
        });

        var sw = Stopwatch.StartNew();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            PipeClient.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus }, TimeSpan.FromMilliseconds(400), CancellationToken.None, host.Name, OwnSession));
        release.Set();

        Assert.True(PipeClient.IsConnectionFailure(ex), ex.ToString());
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(40), $"took {sw.Elapsed}"); // long before the answer, also on a very busy computer
    }

    [Fact]
    public async Task Stopping_the_server_ends_the_loop_with_a_client_waiting()
    {
        var host = Host.Start((r, _) => new IpcResponse { RequestId = r.RequestId, Ok = true }, ioTimeout: TimeSpan.FromMinutes(1));
        using var idle = host.Connect();

        var sw = Stopwatch.StartNew();
        await host.DisposeAsync();

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(40), $"took {sw.Elapsed}"); // long before the time limit of the client
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    private static async Task<bool> ReadsEndOfStreamAsync(NamedPipeClientStream pipe)
    {
        var read = pipe.ReadAsync(new byte[1], 0, 1);
        if (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(30))) != read)
        {
            return false;
        }

        try
        {
            return await read == 0;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private sealed class Host : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly List<string> _log = [];
        private Task _run = Task.CompletedTask;

        public required string Name { get; init; }

        public IReadOnlyList<string> Log
        {
            get
            {
                lock (_log)
                {
                    return _log.ToList();
                }
            }
        }

        public static string NewName() => "J365RM.Test." + Guid.NewGuid().ToString("N");

        public static Host Start(Func<IpcRequest, ClientIdentity, IpcResponse> handler, string? name = null, TimeSpan? ioTimeout = null, int maxPerSession = 16, int rateLimit = 1000, TimeSpan? retryDelay = null)
        {
            var host = new Host { Name = name ?? NewName() };
            var server = new PipeServer((r, who, _) => Task.FromResult(handler(r, who)), new RateLimiter(() => rateLimit, () => DateTime.UtcNow.TimeOfDay), host.Add)
            {
                PipeName = host.Name,
                MaxPerSession = maxPerSession,
                IoTimeout = ioTimeout ?? TimeSpan.FromSeconds(10),
                RetryDelay = retryDelay ?? TimeSpan.FromMilliseconds(100),
                ServerSid = WindowsIdentity.GetCurrent().User!,
            };
            host._run = Task.Run(() => server.RunAsync(host._stop.Token));
            return host;
        }

        public NamedPipeClientStream Connect()
        {
            var c = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            c.Connect(30_000);
            return c;
        }

        public Task<IpcResponse> SendAsync(IpcRequest r) => PipeClient.SendAsync(r, TimeSpan.FromSeconds(30), CancellationToken.None, Name, OwnSession);

        public async Task<IpcResponse> SendWithRetryAsync(IpcRequest r)
        {
            for (var i = 0; ; i++)
            {
                try
                {
                    return await SendAsync(r);
                }
                catch (IOException) when (i < 50)
                {
                    await Task.Delay(50);
                }
            }
        }

        public async Task WaitForLogAsync(string text)
        {
            for (var i = 0; i < 1200; i++)
            {
                lock (_log)
                {
                    if (_log.Any(l => l.Contains(text)))
                    {
                        return;
                    }
                }

                await Task.Delay(25);
            }

            Assert.Fail($"Log entry not found: {text}. Log: {string.Join(" | ", Log)}");
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            await _run;
        }

        private void Add(string message, bool warning)
        {
            lock (_log)
            {
                _log.Add(message);
            }
        }
    }
}

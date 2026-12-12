using System.Buffers.Binary;
using RebootManager.Core.Branding;
using RebootManager.Core.Policy;
using RebootManager.Core.Simulation;
using RebootManager.Core.Templating;
using RebootManager.IPC;
using Xunit;

namespace RebootManager.Core.Tests;

public class TemplateTests
{
    private static readonly Dictionary<string, string> Values = new()
    {
        ["UserName"] = "Ana",
        ["ComputerName"] = "PC-01",
        ["UptimeDays"] = "5",
        ["UptimeHours"] = "3",
        ["Deadline"] = "Mon 10:00",
        ["RemainingSnoozes"] = "2",
        ["DepartmentName"] = "TI\u0007",
    };

    [Fact]
    public void Renders_variables_line_breaks_and_strips_control_characters()
    {
        var text = MessageTemplate.Render("Olá, {UserName}!\\nSeu computador {ComputerName} está há {UptimeDays} dias e {UptimeHours} horas.\\n{DepartmentName}", Values);
        Assert.Equal("Olá, Ana!\nSeu computador PC-01 está há 5 dias e 3 horas.\nTI", text);
    }

    [Theory]
    [InlineData("<Button Click=\"x\"/> {UserName}", "<Button Click=\"x\"/> Ana")]
    [InlineData("$(Remove-Item C:\\) {Unknown} {UserName", "$(Remove-Item C:\\) {Unknown} {UserName")]
    [InlineData("<script>alert(1)</script>", "<script>alert(1)</script>")]
    public void Markup_and_code_are_kept_as_literal_text(string input, string expected)
    {
        Assert.Equal(expected, MessageTemplate.Render(input, Values));
    }

    [Fact]
    public void Output_is_bounded_and_unknown_variables_reported()
    {
        Assert.True(MessageTemplate.Render(new string('a', 10_000), Values).Length <= MessageTemplate.MaxOutputLength);
        Assert.Equal(["Nope"], MessageTemplate.UnknownVariables("x {Nope} {UserName}"));
        Assert.Equal(15, MessageTemplate.Variables.Count);
    }
}

public class BrandingTests
{
    internal static byte[] Png(int w, int h)
    {
        var d = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(d, 0);
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(16), (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(20), (uint)h);
        return d;
    }

    private static byte[] Jpeg(int w, int h)
    {
        var d = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0, 0, 0, 0, 0x03, 0, 0, 0, 0 };
        BinaryPrimitives.WriteUInt16BigEndian(d.AsSpan(13), (ushort)h);
        BinaryPrimitives.WriteUInt16BigEndian(d.AsSpan(15), (ushort)w);
        return d;
    }

    private static byte[] Ico()
    {
        var d = new byte[6 + 16 + 40];
        d[2] = 1;
        d[4] = 1;
        d[6] = 32;
        d[7] = 32;
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(14), 40);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(18), 22);
        return d;
    }

    [Fact]
    public void Validates_png_jpeg_ico_by_content()
    {
        Assert.Equal(ImageFormat.Png, ImageValidator.Check(Png(200, 100)).Format);
        var j = ImageValidator.Check(Jpeg(640, 480));
        Assert.True(j.IsValid);
        Assert.Equal((640, 480), (j.Width, j.Height));
        Assert.Equal(ImageFormat.Ico, ImageValidator.Check(Ico()).Format);
    }

    [Fact]
    public void Rejects_invalid_images()
    {
        Assert.False(ImageValidator.Check("MZ\x90\0 this is an executable"u8).IsValid);
        Assert.False(ImageValidator.Check([]).IsValid);
        Assert.False(ImageValidator.Check(Png(5000, 10)).IsValid);
        Assert.False(ImageValidator.Check(new byte[ImageValidator.MaxBytes + 1]).IsValid);
        Assert.False(ImageValidator.Check(Png(10, 10), new string('0', 64)).IsValid);
        var ok = ImageValidator.Check(Png(10, 10));
        Assert.True(ImageValidator.Check(Png(10, 10), ok.Sha256.ToLowerInvariant()).IsValid);
    }

    [Theory]
    [InlineData(@"C:\ProgramData\Jornada365\RebootManager\Assets\logo.png", ResourceLocationKind.LocalFile)]
    [InlineData(@"\\files01\branding\logo.jpg", ResourceLocationKind.Unc)]
    [InlineData("https://cdn.contoso.com/img/logo.ico", ResourceLocationKind.Https)]
    public void Accepts_valid_locations(string text, ResourceLocationKind kind)
    {
        var l = ResourceLocation.Parse(text);
        Assert.True(l.IsValid, l.Error);
        Assert.Equal(kind, l.Kind);
    }

    [Theory]
    [InlineData(@"logo.png")]
    [InlineData(@"C:\ProgramData\..\Windows\logo.png")]
    [InlineData(@"C:\x\logo.png:evil.exe")]
    [InlineData(@"C:\x\logo.exe")]
    [InlineData("http://cdn.contoso.com/logo.png")]
    [InlineData("https://user:pass@cdn.contoso.com/logo.png")]
    [InlineData("file:///C:/x/logo.png")]
    [InlineData(@"\\?\C:\x\logo.png")]
    [InlineData(@"\\server\logo.png")]
    public void Rejects_unsafe_locations(string text) => Assert.False(ResourceLocation.Parse(text).IsValid);

    [Fact]
    public async Task Resolver_falls_back_to_built_in_and_survives_network_failure()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rm-brand-" + Guid.NewGuid().ToString("N"));
        var src = Path.Combine(dir, "src");
        Directory.CreateDirectory(src);
        try
        {
            var bad = Path.Combine(src, "bad.png");
            File.WriteAllText(bad, "not an image");
            var good = Path.Combine(src, "good.png");
            File.WriteAllBytes(good, Png(64, 64));
            var p = PolicySettings.Default with
            {
                LogoPath = OperatingSystem.IsWindows() ? good : "",
                BannerPath = OperatingSystem.IsWindows() ? bad : "",
                NotificationIconPath = "https://cdn.contoso.com/icon.png",
                AllowRemoteBranding = true,
                AllowedBrandingHosts = "cdn.contoso.com",
            };
            var resolver = new BrandingResolver(Path.Combine(dir, "cache"), new FailingFetcher());
            var r = await resolver.ResolveAsync(p, CancellationToken.None);
            Assert.Null(r.Single(a => a.Asset == BrandingAsset.Icon).CachePath);
            Assert.Contains("offline", r.Single(a => a.Asset == BrandingAsset.Icon).Error);
            if (OperatingSystem.IsWindows())
            {
                Assert.NotNull(r.Single(a => a.Asset == BrandingAsset.Logo).CachePath);
                Assert.Null(r.Single(a => a.Asset == BrandingAsset.Banner).CachePath);
            }

            var disabled = await new BrandingResolver(Path.Combine(dir, "cache"), new FailingFetcher()).ResolveAsync(p with { AllowRemoteBranding = false }, CancellationToken.None);
            Assert.Contains("disabled", disabled.Single(a => a.Asset == BrandingAsset.Icon).Error);
            var host = await new BrandingResolver(Path.Combine(dir, "cache"), new FailingFetcher()).ResolveAsync(p with { AllowedBrandingHosts = "other.com" }, CancellationToken.None);
            Assert.Contains("not in the allowed list", host.Single(a => a.Asset == BrandingAsset.Icon).Error);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private sealed class FailingFetcher : IRemoteResourceFetcher
    {
        public Task<byte[]?> FetchAsync(ResourceLocation location, int maxBytes, IReadOnlyCollection<string> allowedHosts, CancellationToken ct) =>
            throw new HttpRequestException("offline");
    }
}

public class IpcTests
{
    [Fact]
    public async Task Framing_round_trip()
    {
        var ms = new MemoryStream();
        var req = new IpcRequest { Command = IpcCommand.Snooze, SnoozeMinutes = 60 };
        await IpcProtocol.WriteAsync(ms, IpcJson.Serialize(req), CancellationToken.None);
        ms.Position = 0;
        var back = IpcJson.DeserializeRequest((await IpcProtocol.ReadAsync(ms, CancellationToken.None))!);
        Assert.Equal(req, back);
    }

    [Fact]
    public async Task Oversized_and_truncated_messages_are_rejected()
    {
        var ms = new MemoryStream();
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, IpcProtocol.MaxMessageBytes + 1);
        ms.Write(header);
        ms.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => IpcProtocol.ReadAsync(ms, CancellationToken.None));
        var t = new MemoryStream();
        BinaryPrimitives.WriteInt32LittleEndian(header, 100);
        t.Write(header);
        t.Write(new byte[10]);
        t.Position = 0;
        await Assert.ThrowsAsync<EndOfStreamException>(() => IpcProtocol.ReadAsync(t, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() => IpcProtocol.WriteAsync(new MemoryStream(), new byte[IpcProtocol.MaxMessageBytes + 1], CancellationToken.None));
    }

    [Fact]
    public void Unknown_commands_and_fields_are_rejected()
    {
        Assert.Throws<System.Text.Json.JsonException>(() => IpcJson.DeserializeRequest("""{"command":"RunPowerShell"}"""u8));
        var now = DateTime.UtcNow;
        Assert.NotNull(RequestValidator.Validate(new IpcRequest { Command = (IpcCommand)99 }, now));
        Assert.NotNull(RequestValidator.Validate(new IpcRequest { Command = IpcCommand.Snooze, SnoozeMinutes = 0 }, now));
        Assert.NotNull(RequestValidator.Validate(new IpcRequest { Command = IpcCommand.ScheduleRestart, ScheduleUtc = now.AddDays(60) }, now));
        Assert.NotNull(RequestValidator.Validate(new IpcRequest { Command = IpcCommand.ReportNotification, Report = "Shown", Channel = "cmd.exe" }, now));
        Assert.NotNull(RequestValidator.Validate(new IpcRequest { Command = IpcCommand.Log, LogLevel = "Information", LogMessage = new string('x', 3000) }, now));
        Assert.NotNull(RequestValidator.Validate(new IpcRequest { Command = IpcCommand.GetStatus, Version = 2 }, now));
        Assert.Null(RequestValidator.Validate(new IpcRequest { Command = IpcCommand.Snooze }, now));
        Assert.Null(RequestValidator.Validate(new IpcRequest { Command = IpcCommand.ScheduleRestart, ScheduleUtc = now.AddHours(2) }, now));
    }

    [Fact]
    public void Client_permissions_and_rate_limit()
    {
        Assert.False(new ClientIdentity(1, 0, "S-1-5-18", "SYSTEM", true, true, false).CanAct);
        Assert.True(new ClientIdentity(1, 0, "S-1-5-18", "SYSTEM", true, true, false).CanAdminister);
        Assert.True(new ClientIdentity(1, 2, "S-1-5-21-1", "ana", false, false, true).CanAct);
        Assert.False(new ClientIdentity(1, 2, "S-1-5-21-1", "ana", false, false, true).CanAdminister);
        Assert.False(new ClientIdentity(1, 2, "S-1-5-21-1", "svc", false, false, false).CanAct);
        var now = DateTime.UtcNow;
        var rl = new RateLimiter(() => 3, () => now);
        Assert.True(rl.Allow(10) && rl.Allow(10) && rl.Allow(10));
        Assert.False(rl.Allow(10));
        Assert.True(rl.Allow(11));
        now = now.AddMinutes(2);
        Assert.True(rl.Allow(10));
    }
}

public class SimulatorTests
{
    [Fact]
    public void Balanced_profile_simulation_snoozes_five_times_and_never_restarts_for_real()
    {
        var p = PolicyLoader.Load(ReferenceProfiles.All["Balanced"]).Settings;
        var steps = Simulator.Run(p, SimulatedUser.AlwaysSnooze, TimeSpan.FromDays(3), TestMachine_Start, TimeSpan.FromHours(119));
        Assert.Equal(5, steps.Count(s => s.What.StartsWith("[1301]", StringComparison.Ordinal)));
        Assert.Contains(steps, s => s.What.StartsWith("SIMULATED restart", StringComparison.Ordinal));
        Assert.Contains(steps, s => s.What.Contains("[1010]", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(PolicyTests.Profiles), MemberType = typeof(PolicyTests))]
    public void Every_profile_simulates(string name)
    {
        var p = PolicyLoader.Load(ReferenceProfiles.All[name]).Settings;
        var steps = Simulator.Run(p, SimulatedUser.Ignore, TimeSpan.FromDays(16), TestMachine_Start);
        var restarts = steps.Count(s => s.What.StartsWith("SIMULATED restart", StringComparison.Ordinal));
        if (name is "Audit" or "NotificationOnly")
        {
            Assert.Equal(0, restarts);
        }
        else
        {
            Assert.True(restarts >= 1, name);
        }
    }

    private static readonly DateTime TestMachine_Start = new(2026, 3, 2, 8, 0, 0, DateTimeKind.Utc);
}

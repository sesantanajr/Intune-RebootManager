using System.Net.Http;
using RebootManager.Core.Branding;
using RebootManager.Core.Policy;

namespace RebootManager.Core.Tests;

/// <summary>The service starts before the network: a download that fails must not take the company logo away.</summary>
public sealed class BrandingCacheTests : IDisposable
{
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "rm-brand-" + Guid.NewGuid().ToString("N"));
    private readonly Fetcher _web = new();
    private readonly PolicySettings _policy = PolicySettings.Default with
    {
        LogoPath = "https://cdn.contoso.com/logo.png",
        AllowRemoteBranding = true,
        AllowedBrandingHosts = "cdn.contoso.com",
    };

    public void Dispose()
    {
        if (Directory.Exists(_cache))
        {
            Directory.Delete(_cache, true);
        }
    }

    private async Task<ResolvedAsset> LogoAsync(PolicySettings p) =>
        (await new BrandingResolver(_cache, _web).ResolveAsync(p, CancellationToken.None)).Single(a => a.Asset == BrandingAsset.Logo);

    [Fact]
    public async Task Last_downloaded_image_is_used_while_the_download_fails()
    {
        var downloaded = await LogoAsync(_policy);
        Assert.False(downloaded.Retry);

        _web.Failure = new HttpRequestException("offline");
        for (var i = 0; i < 2; i++)
        {
            var offline = await LogoAsync(_policy);

            Assert.Equal(downloaded.CachePath, offline.CachePath);
            Assert.True(File.Exists(offline.CachePath));
            Assert.True(offline.Retry);
            Assert.Contains("offline", offline.Error);
        }
    }

    [Fact]
    public async Task Image_of_another_address_or_with_another_hash_is_not_reused()
    {
        await LogoAsync(_policy);
        _web.Failure = new HttpRequestException("offline");

        Assert.Null((await LogoAsync(_policy with { LogoSha256 = new string('a', 64) })).CachePath);
        _web.Failure = null;
        await LogoAsync(_policy);
        _web.Failure = new HttpRequestException("offline");
        var other = await LogoAsync(_policy with { LogoPath = "https://cdn.contoso.com/new-logo.png" });

        Assert.Null(other.CachePath);
        Assert.True(other.Retry);
    }

    [Fact]
    public async Task Any_failure_of_the_download_is_reported_and_not_thrown()
    {
        _web.Failure = new ObjectDisposedException("response"); // what a stalled download ends with
        var r = await LogoAsync(_policy);

        Assert.Null(r.CachePath);
        Assert.True(r.Retry);
    }

    [Fact]
    public async Task Mistakes_in_the_policy_are_not_retried()
    {
        Assert.False((await LogoAsync(_policy with { AllowedBrandingHosts = "other.com" })).Retry);
        Assert.False((await LogoAsync(_policy with { LogoPath = @"C:\Windows\no-such-logo.png" })).Retry);
        Assert.False((await LogoAsync(_policy with { LogoPath = "" })).Retry);
    }

    private sealed class Fetcher : IRemoteResourceFetcher
    {
        public Exception? Failure { get; set; }

        public Task<byte[]?> FetchAsync(ResourceLocation location, int maxBytes, IReadOnlyCollection<string> allowedHosts, CancellationToken ct) =>
            Failure is null ? Task.FromResult<byte[]?>(BrandingTests.Png(64, 64)) : throw Failure;
    }
}

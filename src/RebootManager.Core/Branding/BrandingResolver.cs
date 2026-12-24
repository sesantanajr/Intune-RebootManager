using System.Net.Http;
using RebootManager.Core.Policy;

namespace RebootManager.Core.Branding;

public enum BrandingAsset
{
    Logo,
    Banner,
    Icon,
}

/// <summary>Copies remote images (UNC/https) through an allow-list. Implemented by the service; never executes content.</summary>
public interface IRemoteResourceFetcher
{
    /// <summary>Returns the bytes or null. Must enforce maxBytes, https-only, host allow-list (also after redirects) and timeouts.</summary>
    Task<byte[]?> FetchAsync(ResourceLocation location, int maxBytes, IReadOnlyCollection<string> allowedHosts, CancellationToken ct);
}

public sealed record ResolvedAsset(BrandingAsset Asset, string? CachePath, string Source, string? Error);

/// <summary>Resolves each branding image to a validated copy in the protected cache folder. Missing or invalid images resolve to
/// null and the UI uses its built-in image; branding problems never stop the solution.</summary>
public sealed class BrandingResolver(string cacheDirectory, IRemoteResourceFetcher? fetcher)
{
    public async Task<IReadOnlyList<ResolvedAsset>> ResolveAsync(PolicySettings policy, CancellationToken ct)
    {
        var list = new List<ResolvedAsset>
        {
            await ResolveOneAsync(BrandingAsset.Logo, policy.LogoPath, policy.LogoSha256, policy, ct).ConfigureAwait(false),
            await ResolveOneAsync(BrandingAsset.Banner, policy.BannerPath, policy.BannerSha256, policy, ct).ConfigureAwait(false),
            await ResolveOneAsync(BrandingAsset.Icon, policy.NotificationIconPath, policy.IconSha256, policy, ct).ConfigureAwait(false),
        };
        CleanCache(list);
        return list;
    }

    private async Task<ResolvedAsset> ResolveOneAsync(BrandingAsset asset, string path, string sha, PolicySettings policy, CancellationToken ct)
    {
        var loc = ResourceLocation.Parse(path);
        if (loc.Kind == ResourceLocationKind.None)
        {
            return new ResolvedAsset(asset, null, "built-in", loc.Error);
        }

        byte[]? data;
        try
        {
            if (loc.IsRemote)
            {
                if (!policy.AllowRemoteBranding)
                {
                    return new ResolvedAsset(asset, null, "built-in", "Remote branding resources are disabled by policy.");
                }

                if (!policy.AllowedBrandingHostNames.Contains(loc.Host!.ToLowerInvariant()))
                {
                    return new ResolvedAsset(asset, null, "built-in", $"Host {loc.Host} is not in the allowed list.");
                }

                if (fetcher is null)
                {
                    return new ResolvedAsset(asset, null, "built-in", "No remote fetcher available.");
                }

                data = await fetcher.FetchAsync(loc, ImageValidator.MaxBytes, policy.AllowedBrandingHostNames, ct).ConfigureAwait(false);
            }
            else
            {
                data = ReadLocal(loc.Value);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or TaskCanceledException)
        {
            return new ResolvedAsset(asset, null, "built-in", ex.Message);
        }

        if (data is null)
        {
            return new ResolvedAsset(asset, null, "built-in", "Image not found or too large.");
        }

        var check = ImageValidator.Check(data, sha.Length == 64 ? sha : null);
        if (!check.IsValid)
        {
            return new ResolvedAsset(asset, null, "built-in", check.Error);
        }

        if (sha.Length > 0 && sha.Length != 64)
        {
            return new ResolvedAsset(asset, null, "built-in", "Invalid SHA-256 in policy.");
        }

        var ext = check.Format switch { ImageFormat.Png => ".png", ImageFormat.Jpeg => ".jpg", _ => ".ico" };
        var target = Path.Combine(cacheDirectory, $"{asset.ToString().ToLowerInvariant()}-{check.Sha256[..16]}{ext}");
        if (!File.Exists(target))
        {
            Directory.CreateDirectory(cacheDirectory);
            var tmp = target + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, target, overwrite: true);
        }

        return new ResolvedAsset(asset, target, loc.Kind.ToString(), null);
    }

    private static byte[]? ReadLocal(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > ImageValidator.MaxBytes)
        {
            return null;
        }

        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException("Branding images that are links or reparse points are not accepted.");
        }

        return File.ReadAllBytes(path);
    }

    private void CleanCache(IReadOnlyList<ResolvedAsset> keep)
    {
        if (!Directory.Exists(cacheDirectory))
        {
            return;
        }

        var keepSet = new HashSet<string>(keep.Where(k => k.CachePath is not null).Select(k => k.CachePath!), StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.EnumerateFiles(cacheDirectory))
        {
            if (!keepSet.Contains(f))
            {
                try
                {
                    File.Delete(f);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }
}

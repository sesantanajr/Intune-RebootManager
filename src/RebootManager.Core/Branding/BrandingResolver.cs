using System.Security.Cryptography;
using System.Text;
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

/// <param name="Asset">Which image.</param>
/// <param name="CachePath">Validated copy to show, or null for the built-in image.</param>
/// <param name="Source">Where the copy came from.</param>
/// <param name="Error">What went wrong, also when an older copy is used.</param>
/// <param name="Retry">The failure may be temporary: try again later.</param>
public sealed record ResolvedAsset(BrandingAsset Asset, string? CachePath, string Source, string? Error, bool Retry = false);

/// <summary>Resolves each branding image to a validated copy in the protected cache folder. Missing or invalid images resolve to
/// null and the UI uses its built-in image; a remote image that cannot be downloaded resolves to its last good copy. Branding problems
/// never stop the solution.</summary>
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
        ResolvedAsset BuiltIn(string? error) => new(asset, null, "built-in", error);

        var loc = ResourceLocation.Parse(path);
        if (loc.Kind == ResourceLocationKind.None)
        {
            return BuiltIn(loc.Error);
        }

        if (sha.Length is not (0 or 64))
        {
            return BuiltIn("Invalid SHA-256 in policy.");
        }

        if (loc.IsRemote && !policy.AllowRemoteBranding)
        {
            return BuiltIn("Remote branding resources are disabled by policy.");
        }

        if (loc.IsRemote && !policy.AllowedBrandingHostNames.Contains(loc.Host!.ToLowerInvariant()))
        {
            return BuiltIn($"Host {loc.Host} is not in the allowed list.");
        }

        // The name says which address the copy came from, so that it can stand in for that address, and no other, when a download fails.
        var name = $"{asset.ToString().ToLowerInvariant()}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(loc.Value)))[..8]}-";
        string error;
        try
        {
            var data = loc.IsRemote
                ? await (fetcher ?? throw new InvalidOperationException("No remote fetcher available.")).FetchAsync(loc, ImageValidator.MaxBytes, policy.AllowedBrandingHostNames, ct).ConfigureAwait(false)
                : ReadLocal(loc.Value);
            var check = data is null ? null : ImageValidator.Check(data, sha.Length == 64 ? sha : null);
            if (data is not null && check is { IsValid: true })
            {
                var ext = check.Format switch { ImageFormat.Png => ".png", ImageFormat.Jpeg => ".jpg", _ => ".ico" };
                return new ResolvedAsset(asset, Store(name + check.Sha256[..16] + ext, data), loc.Kind.ToString(), null);
            }

            error = check is null ? "Image not found or too large." : check.Error ?? "Invalid image.";
        }
        catch (Exception ex)
        {
            error = ex.Message; // whatever went wrong with an image, the solution keeps working without it
        }

        return loc.IsRemote ? new ResolvedAsset(asset, LastCopy(name, sha), "cache", error, Retry: true) : BuiltIn(error);
    }

    private string Store(string name, byte[] data)
    {
        var target = Path.Combine(cacheDirectory, name);
        if (!File.Exists(target))
        {
            Directory.CreateDirectory(cacheDirectory);
            var tmp = target + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, target, overwrite: true);
        }

        return target;
    }

    private string? LastCopy(string name, string sha)
    {
        if (!Directory.Exists(cacheDirectory))
        {
            return null;
        }

        return new DirectoryInfo(cacheDirectory).GetFiles(name + "*")
            .Where(f => f.Extension != ".tmp" && f.Length <= ImageValidator.MaxBytes)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault(f => ImageValidator.Check(File.ReadAllBytes(f.FullName), sha.Length == 64 ? sha : null).IsValid)?.FullName;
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

namespace RebootManager.Core.Branding;

public enum ResourceLocationKind
{
    None,
    LocalFile,
    Unc,
    Https,
}

/// <summary>Validated location of a branding image. Rejects relative paths, traversal, device paths, alternate data streams,
/// non-https URLs, URLs with credentials and unsupported extensions.</summary>
public sealed record ResourceLocation(ResourceLocationKind Kind, string Value, string? Error)
{
    public static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".ico" };

    public bool IsValid => Error is null && Kind != ResourceLocationKind.None;

    public bool IsRemote => Kind is ResourceLocationKind.Unc or ResourceLocationKind.Https;

    public string? Host => Kind switch
    {
        ResourceLocationKind.Https => new Uri(Value).Host,
        ResourceLocationKind.Unc => Value.TrimStart('\\').Split('\\')[0],
        _ => null,
    };

    public static ResourceLocation Parse(string? text)
    {
        if (text is null || string.IsNullOrWhiteSpace(text))
        {
            return new ResourceLocation(ResourceLocationKind.None, "", null);
        }

        text = text.Trim();
        if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                return Invalid("Invalid https URL.");
            }

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                return Invalid("Credentials in URLs are not allowed.");
            }

            return CheckExtension(new ResourceLocation(ResourceLocationKind.Https, uri.AbsoluteUri, null), uri.AbsolutePath);
        }

        if (text.Contains("://", StringComparison.Ordinal))
        {
            return Invalid("Only https:// URLs are accepted.");
        }

        if (text.StartsWith(@"\\?\", StringComparison.Ordinal) || text.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return Invalid("Device paths are not accepted.");
        }

        if (text.Any(c => c < ' ' || c is '*' or '?' or '"' or '<' or '>' or '|'))
        {
            return Invalid("Invalid characters in path.");
        }

        var segments = text.Replace('/', '\\').Split('\\');
        if (segments.Any(s => s is ".." or "."))
        {
            return Invalid("Relative segments are not accepted.");
        }

        if (text.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var parts = text[2..].Split(['\\'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
            {
                return Invalid(@"UNC path must be \\server\share\file.");
            }

            if (text.IndexOf(':', 2) >= 0)
            {
                return Invalid("Alternate data streams are not accepted.");
            }

            return CheckExtension(new ResourceLocation(ResourceLocationKind.Unc, text, null), text);
        }

        if (text.Length < 4 || text[0] is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z') || text[1] != ':' || text[2] != '\\')
        {
            return Invalid("Local path must be absolute (for example C:\\ProgramData\\...).");
        }

        if (text.IndexOf(':', 2) >= 0)
        {
            return Invalid("Alternate data streams are not accepted.");
        }

        return CheckExtension(new ResourceLocation(ResourceLocationKind.LocalFile, text, null), text);
    }

    private static ResourceLocation CheckExtension(ResourceLocation loc, string path)
    {
        var dot = path.LastIndexOf('.');
        var ext = dot >= 0 ? path[dot..] : "";
        return AllowedExtensions.Contains(ext) ? loc : Invalid("Only PNG, JPG and ICO images are accepted.");
    }

    private static ResourceLocation Invalid(string error) => new(ResourceLocationKind.None, "", error);
}

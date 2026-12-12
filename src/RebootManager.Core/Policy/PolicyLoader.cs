using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace RebootManager.Core.Policy;

public enum PolicyIssueSeverity
{
    Warning,
    Error,
}

public sealed record PolicyIssue(PolicyIssueSeverity Severity, string ValueName, string Message)
{
    public override string ToString() => $"{Severity}: {ValueName}: {Message}";
}

/// <summary>Result of loading and validating the policy.</summary>
public sealed class PolicyLoadResult
{
    public required PolicySettings Settings { get; init; }

    /// <summary>Validated raw values that were present in the registry (value name -> int or string).</summary>
    public required IReadOnlyDictionary<string, object> Configured { get; init; }

    public required IReadOnlyList<PolicyIssue> Issues { get; init; }

    /// <summary>SHA-256 of the effective values: changes only when the effective policy changes.</summary>
    public required string Hash { get; init; }

    public bool IsValid => Issues.All(i => i.Severity != PolicyIssueSeverity.Error);

    public bool IsConfigured(string valueName) => Configured.ContainsKey(valueName);
}

/// <summary>Reads the raw registry values, validates type and range against the generated catalog, then runs the semantic validation.</summary>
public static class PolicyLoader
{
    private static readonly Dictionary<string, PolicyValueDefinition> ByName =
        PolicyCatalog.Values.ToDictionary(v => v.ValueName, StringComparer.OrdinalIgnoreCase);

    public static PolicyLoadResult Load(IPolicySource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        IReadOnlyDictionary<string, object?> raw;
        var issues = new List<PolicyIssue>();
        try
        {
            raw = source.ReadRaw();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            issues.Add(new PolicyIssue(PolicyIssueSeverity.Error, "*", "Policy key could not be read: " + ex.Message));
            raw = new Dictionary<string, object?>();
        }

        var configured = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (name, value) in raw)
        {
            if (!ByName.TryGetValue(name, out var def))
            {
                issues.Add(new PolicyIssue(PolicyIssueSeverity.Warning, name, "Unknown value ignored."));
                continue;
            }

            if (TryNormalize(def, value, out var normalized, out var error))
            {
                configured[def.ValueName] = normalized!;
            }
            else
            {
                issues.Add(new PolicyIssue(PolicyIssueSeverity.Error, def.ValueName, error!));
            }
        }

        var settings = PolicySettings.FromValues(configured) with
        {
            ActiveHoursConfigured = configured.ContainsKey(nameof(PolicySettings.ActiveHoursStart)) || configured.ContainsKey(nameof(PolicySettings.ActiveHoursEnd)),
        };
        issues.AddRange(PolicyValidator.Validate(settings));
        return new PolicyLoadResult
        {
            Settings = settings,
            Configured = configured,
            Issues = issues,
            Hash = ComputeHash(settings),
        };
    }

    /// <summary>Loads a set of values (reference profile, JSON example) without a registry.</summary>
    public static PolicyLoadResult Load(IReadOnlyDictionary<string, object> values) =>
        Load(new DictionaryPolicySource(values.ToDictionary(k => k.Key, k => (object?)k.Value)));

    public static string ComputeHash(PolicySettings settings)
    {
        var sb = new StringBuilder();
        foreach (var (k, v) in settings.ToValues().OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            sb.Append(k).Append('=').Append(Convert.ToString(v, CultureInfo.InvariantCulture)).Append('\n');
        }

        sb.Append("ActiveHoursConfigured=").Append(settings.ActiveHoursConfigured);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    internal static bool TryNormalize(PolicyValueDefinition def, object? value, out object? normalized, out string? error)
    {
        normalized = null;
        error = null;
        switch (def.Kind)
        {
            case PolicyValueKind.Text:
                if (value is not string s)
                {
                    error = "Expected REG_SZ.";
                    return false;
                }

                if (s.Length > def.MaxLength)
                {
                    error = $"Longer than {def.MaxLength} characters.";
                    return false;
                }

                normalized = s.Trim();
                return true;

            default:
                long n;
                switch (value)
                {
                    case int i: n = i; break;
                    case long l: n = l; break;
                    case uint u: n = u; break;
                    case string str when long.TryParse(str.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                        // Some tools write numbers as REG_SZ; accept them but never as hex or with units.
                        n = parsed;
                        break;
                    default:
                        error = "Expected REG_DWORD.";
                        return false;
                }

                if (n < def.Min || n > def.Max)
                {
                    error = $"Value {n} outside {def.Min}-{def.Max}.";
                    return false;
                }

                normalized = (int)n;
                return true;
        }
    }
}

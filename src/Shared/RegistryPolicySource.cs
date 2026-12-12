using Microsoft.Win32;
using RebootManager.Core.Policy;

namespace RebootManager.Shared;

/// <summary>HKLM\SOFTWARE\Policies\Jornada365\RebootManager (64-bit view). Environment variables are never expanded.</summary>
internal sealed class RegistryPolicySource : IPolicySource
{
    public IReadOnlyDictionary<string, object?> ReadRaw()
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = hklm.OpenSubKey(PolicyCatalog.RegistryKey, writable: false);
        if (key is null)
        {
            return result;
        }

        foreach (var name in key.GetValueNames())
        {
            if (name.Length == 0)
            {
                continue;
            }

            result[name] = key.GetValueKind(name) switch
            {
                RegistryValueKind.DWord => key.GetValue(name) is int i ? i : null,
                RegistryValueKind.QWord => key.GetValue(name) is long l ? l : null,
                RegistryValueKind.String or RegistryValueKind.ExpandString => key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string,
                _ => key.GetValue(name),
            };
        }

        return result;
    }
}

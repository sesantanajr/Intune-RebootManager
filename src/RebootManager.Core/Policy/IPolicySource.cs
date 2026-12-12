namespace RebootManager.Core.Policy;

/// <summary>Reads the raw values of the policy key. Windows: HKLM\SOFTWARE\Policies\Jornada365\RebootManager.</summary>
public interface IPolicySource
{
    /// <summary>Raw values: int (REG_DWORD), long (REG_QWORD), string (REG_SZ/REG_EXPAND_SZ) or other objects for unsupported types.
    /// Returns an empty dictionary when the key does not exist.</summary>
    IReadOnlyDictionary<string, object?> ReadRaw();
}

/// <summary>In-memory policy source (tests, simulation, reference profiles).</summary>
public sealed class DictionaryPolicySource(IReadOnlyDictionary<string, object?> values) : IPolicySource
{
    public IReadOnlyDictionary<string, object?> ReadRaw() => values;
}

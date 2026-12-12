namespace RebootManager.Core.Policy;

public enum PolicyValueKind
{
    Boolean,
    Number,
    Enum,
    Text,
}

/// <summary>Definition of one registry value of the policy key (generated catalog).</summary>
/// <param name="ValueName">Registry value name.</param>
/// <param name="Kind">Expected data kind.</param>
/// <param name="PolicyName">ADMX policy that writes the value.</param>
/// <param name="Default">Default (int for Boolean/Number/Enum).</param>
/// <param name="Min">Minimum (Boolean/Number/Enum).</param>
/// <param name="Max">Maximum (Boolean/Number/Enum).</param>
/// <param name="MaxLength">Maximum length (Text).</param>
public sealed record PolicyValueDefinition(string ValueName, PolicyValueKind Kind, string PolicyName, int Default, int Min, int Max, int MaxLength)
{
    /// <summary>Default for Text values.</summary>
    public string TextDefault { get; init; } = "";

    public PolicyValueDefinition(string valueName, PolicyValueKind kind, string policyName, string textDefault, int min, int max, int maxLength)
        : this(valueName, kind, policyName, 0, min, max, maxLength)
    {
        TextDefault = textDefault;
    }
}

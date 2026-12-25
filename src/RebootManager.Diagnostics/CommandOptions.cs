using System.Globalization;

namespace RebootManager.Diagnostics;

/// <summary>Options of one command. A mistyped name or value is an error: silently using a default would give a wrong answer.</summary>
internal sealed class CommandOptions
{
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

    private CommandOptions()
    {
    }

    public static CommandOptions Parse(IReadOnlyList<string> args, IReadOnlyList<string>? withValue = null, IReadOnlyList<string>? flags = null)
    {
        var options = new CommandOptions();
        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            if (flags?.Contains(name, StringComparer.OrdinalIgnoreCase) == true)
            {
                options._values[name] = null;
            }
            else if (withValue?.Contains(name, StringComparer.OrdinalIgnoreCase) != true)
            {
                throw new ArgumentException($"Unknown option '{name}'. Use 'help' to list the options.");
            }
            else if (++i < args.Count && !args[i].StartsWith("--", StringComparison.Ordinal))
            {
                options._values[name] = args[i];
            }
            else
            {
                throw new ArgumentException($"{name} needs a value.");
            }
        }

        return options;
    }

    public bool Has(string name) => _values.ContainsKey(name);

    public string? Text(string name) => _values.TryGetValue(name, out var value) ? value : null;

    /// <summary>One of the allowed values, in its canonical spelling.</summary>
    public string Choice(string name, string fallback, IEnumerable<string> allowed)
    {
        if (Text(name) is not { } text)
        {
            return fallback;
        }

        return allowed.FirstOrDefault(a => string.Equals(a, text, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"{name} must be one of: {string.Join(", ", allowed)}.");
    }

    public int Number(string name, int fallback, int minimum, int maximum)
    {
        if (Text(name) is not { } text)
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number >= minimum && number <= maximum
            ? number
            : throw new ArgumentException($"{name} must be a whole number from {minimum} to {maximum}.");
    }
}

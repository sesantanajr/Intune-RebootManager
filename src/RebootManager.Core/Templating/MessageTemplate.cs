using System.Text;

namespace RebootManager.Core.Templating;

/// <summary>Plain-text variable substitution for administrator messages. The result is only ever assigned to text properties
/// (TextBlock.Text, toast text nodes created through the XML DOM), so no markup is interpreted. Control characters are removed,
/// the two-character sequence \n becomes a line break and the output length is bounded.</summary>
public static class MessageTemplate
{
    public static readonly IReadOnlyList<string> Variables =
    [
        "CompanyName", "DepartmentName", "UserName", "ComputerName", "UptimeDays", "UptimeHours", "UptimeMinutes", "LastBootDate",
        "Deadline", "RemainingTime", "RemainingSnoozes", "NextSnooze", "Countdown", "SupportEmail", "SupportPhone",
    ];

    private static readonly HashSet<string> Known = new(Variables, StringComparer.Ordinal);

    public const int MaxOutputLength = 4096;

    public static string Render(string template, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(values);
        var sb = new StringBuilder(template.Length + 64);
        for (var i = 0; i < template.Length && sb.Length < MaxOutputLength; i++)
        {
            var c = template[i];
            if (c == '\\' && i + 1 < template.Length && template[i + 1] == 'n')
            {
                sb.Append('\n');
                i++;
                continue;
            }

            if (c == '{')
            {
                var end = template.IndexOf('}', i + 1);
                if (end > i + 1 && end - i <= 32)
                {
                    var name = template.Substring(i + 1, end - i - 1);
                    if (Known.Contains(name))
                    {
                        values.TryGetValue(name, out var v);
                        AppendClean(sb, v ?? string.Empty);
                        i = end;
                        continue;
                    }
                }
            }

            if (c == '\n' || c == '\t' || !char.IsControl(c))
            {
                sb.Append(c);
            }
        }

        if (sb.Length > MaxOutputLength)
        {
            sb.Length = MaxOutputLength;
        }

        return sb.ToString().Trim();
    }

    /// <summary>Names written as {Name} that are not known variables.</summary>
    public static IEnumerable<string> UnknownVariables(string template)
    {
        if (string.IsNullOrEmpty(template))
        {
            yield break;
        }

        var i = 0;
        while ((i = template.IndexOf('{', i)) >= 0)
        {
            var end = template.IndexOf('}', i + 1);
            if (end < 0)
            {
                yield break;
            }

            var name = template.Substring(i + 1, end - i - 1);
            if (name.Length is > 0 and <= 30 && name.All(char.IsLetter) && !Known.Contains(name))
            {
                yield return name;
            }

            i = end + 1;
        }
    }

    private static void AppendClean(StringBuilder sb, string value)
    {
        foreach (var ch in value)
        {
            if (!char.IsControl(ch))
            {
                sb.Append(ch);
            }
        }
    }
}

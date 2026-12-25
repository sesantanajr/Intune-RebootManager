using System.Text;

namespace RebootManager.Core.Platform;

/// <summary>Builds command lines that the Windows argument parser reads back unchanged.</summary>
public static class CommandLine
{
    /// <summary>Quotes when needed. Backslashes are literal unless they precede a quotation mark, where each one is doubled.</summary>
    public static string Quote(string argument)
    {
        if (argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"'))
        {
            return argument;
        }

        var sb = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            sb.Append('\\', c == '"' ? (backslashes * 2) + 1 : backslashes).Append(c);
            backslashes = 0;
        }

        return sb.Append('\\', backslashes * 2).Append('"').ToString();
    }
}

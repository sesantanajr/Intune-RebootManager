using System.Runtime.InteropServices;
using RebootManager.Core.Platform;

namespace RebootManager.Core.Tests;

/// <summary>The judge is the Windows parser itself (CommandLineToArgvW), which every executable of the product uses.</summary>
public sealed class CommandLineTests
{
    [Theory]
    [InlineData("plain")]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData(@"C:\Program Files\Contoso\file.png")]
    [InlineData(@"C:\ends with backslash\")]
    [InlineData("say \"hi\"")]
    [InlineData(@"back\\slashes\""before quote")]
    [InlineData("tab\there")]
    public void Quoted_argument_is_read_back_unchanged(string argument)
    {
        Assert.Equal(["app.exe", argument, "next"], Parse($"app.exe {CommandLine.Quote(argument)} next"));
    }

    private static string[] Parse(string commandLine)
    {
        var list = CommandLineToArgvW(commandLine, out var count);
        try
        {
            return Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * IntPtr.Size))!).ToArray();
        }
        finally
        {
            LocalFree(list);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}

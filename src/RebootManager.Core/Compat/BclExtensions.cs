using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace System;

/// <summary>Members of the current .NET base library that .NET Framework does not have, with the same names and the same behavior,
/// so the rest of the solution reads like any modern C# project. It only contains what the solution uses.</summary>
internal static class BclExtensions
{
    extension(Math)
    {
        public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

        public static long Clamp(long value, long min, long max) => value < min ? min : value > max ? max : value;

        public static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
    }

    extension(Convert)
    {
        public static string ToHexString(byte[] data)
        {
            var sb = new StringBuilder(data.Length * 2);
            foreach (var b in data)
            {
                sb.Append(b.ToString("X2", Globalization.CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }
    }

    extension(SHA256)
    {
        public static byte[] HashData(byte[] data)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(data);
        }
    }

    extension(ArgumentNullException)
    {
        public static void ThrowIfNull([NotNull] object? argument, [CallerArgumentExpression(nameof(argument))] string? name = null)
        {
            if (argument is null)
            {
                throw new ArgumentNullException(name);
            }
        }
    }

    extension(Environment)
    {
        public static int ProcessId => NativeCompat.CurrentProcessId;

        /// <summary>Milliseconds since the kernel started, including sleep and hibernation.</summary>
        public static long TickCount64 => (long)NativeCompat.GetTickCount64();
    }

    extension(File)
    {
        /// <summary>Atomic replacement on the same volume (MoveFileEx), like File.Move(source, target, overwrite) in current .NET.</summary>
        public static void Move(string source, string target, bool overwrite)
        {
            if (!NativeCompat.MoveFileEx(source, target, overwrite ? NativeCompat.MoveFileReplaceExisting : 0))
            {
                var error = Marshal.GetLastWin32Error();
                var message = $"{new Win32Exception(error).Message} ({source} -> {target})";
                throw error == NativeCompat.ErrorAccessDenied ? new UnauthorizedAccessException(message) : new IOException(message, error);
            }
        }
    }

    extension(Enum)
    {
        public static bool IsDefined<TEnum>(TEnum value)
            where TEnum : struct, Enum => Enum.IsDefined(typeof(TEnum), value);

        public static TEnum Parse<TEnum>(string value)
            where TEnum : struct, Enum => (TEnum)Enum.Parse(typeof(TEnum), value);
    }

    /// <summary>Splits a comma-separated text and trims every part.</summary>
    public static string[] SplitTrimmed(this string text, bool removeEmpty)
    {
        var parts = text.Split(',').Select(p => p.Trim());
        return (removeEmpty ? parts.Where(p => p.Length > 0) : parts).ToArray();
    }

    public static bool Contains(this string text, string value, StringComparison comparison) => text.IndexOf(value, comparison) >= 0;

    public static bool Contains(this string text, char value) => text.IndexOf(value) >= 0;

    public static void Deconstruct<TKey, TValue>(this KeyValuePair<TKey, TValue> pair, out TKey key, out TValue value)
    {
        key = pair.Key;
        value = pair.Value;
    }

    public static IEnumerable<T> TakeLast<T>(this IReadOnlyCollection<T> items, int count) => items.Skip(Math.Max(0, items.Count - count));
}

internal static class NativeCompat
{
    internal const uint MoveFileReplaceExisting = 0x1;
    internal const int ErrorAccessDenied = 5;

    internal static readonly int CurrentProcessId = GetOwnProcessId();

    [DllImport("kernel32.dll")]
    internal static extern ulong GetTickCount64();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "MoveFileExW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool MoveFileEx(string existing, string target, uint flags);

    private static int GetOwnProcessId()
    {
        using var self = Diagnostics.Process.GetCurrentProcess();
        return self.Id;
    }
}

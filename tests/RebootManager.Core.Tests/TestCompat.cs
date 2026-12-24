namespace RebootManager.Core.Tests;

/// <summary>Conveniences for the tests only: "3 * TimeSpan.FromHours(1)" and similar.</summary>
internal static class TestCompat
{
    extension(TimeSpan)
    {
        public static TimeSpan operator *(int factor, TimeSpan value) => TimeSpan.FromTicks(value.Ticks * factor);
    }

    public static string Replace(this string text, string oldValue, string newValue, StringComparison comparison)
    {
        Assert.Equal(StringComparison.Ordinal, comparison);
        return text.Replace(oldValue, newValue);
    }

    /// <summary>Awaits the task, or fails instead of hanging the test run.</summary>
    public static async Task WaitOrThrow(this Task task, int milliseconds)
    {
        Assert.True(await Task.WhenAny(task, Task.Delay(milliseconds)) == task, $"Not finished after {milliseconds} ms.");
        await task;
    }

    public static void Write(this Stream stream, byte[] data) => stream.Write(data, 0, data.Length);
}

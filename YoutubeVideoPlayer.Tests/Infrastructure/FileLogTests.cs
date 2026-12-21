using Microsoft.Extensions.Time.Testing;
using YouTubeVideoPlayer.Tests.TestSupport;

namespace YouTubeVideoPlayer.Tests.Infrastructure;

/// <summary>
/// <c>errorlog.txt</c>. Each test has its own file, so they run in parallel with everything else (the log used to be a
/// static class whose path the tests had to redirect one at a time).
/// </summary>
public class FileLogTests
{
    /// <summary>A <see cref="FileLog"/> on a file in a temporary folder.</summary>
    private sealed class TempLog : IDisposable
    {
        private readonly TempDirectory _directory = new();

        public TempLog(TimeProvider? time = null)
        {
            Path = _directory.File(FileLog.FileName);
            Log = new FileLog(Path, time);
        }

        public FileLog Log { get; }

        public string Path { get; }

        public string Content => File.Exists(Path) ? File.ReadAllText(Path) : string.Empty;

        public void Dispose() => _directory.Dispose();
    }

    [Fact]
    public void Log_WritesTimestampedMessageWithSeparator()
    {
        using var file = new TempLog();

        file.Log.Log("Hello log");

        Assert.Matches(@"^\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\] Hello log", file.Content);
        Assert.Contains(new string('-', 80), file.Content);
    }

    [Fact]
    public void TheTimeStamp_ComesFromTheGivenClock_InLocalTime()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 21, 14, 30, 5, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+2", TimeSpan.FromHours(2), "UTC+2", "UTC+2"));
        using var file = new TempLog(time);

        file.Log.Log("Hello log");

        Assert.StartsWith("[2026-12-21 16:30:05] Hello log", file.Content);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Log_IgnoresEmptyMessages(string message)
    {
        using var file = new TempLog();

        file.Log.Log(message);

        Assert.False(File.Exists(file.Path));
    }

    [Fact]
    public void LogWithException_WritesTypeMessageStackTraceAndInnerException()
    {
        using var file = new TempLog();
        Exception exception;
        try
        {
            throw new InvalidOperationException("outer problem", new TimeoutException("inner problem"));
        }
        catch (Exception ex)
        {
            exception = ex;
        }

        file.Log.Log("While testing", exception);

        var content = file.Content;
        Assert.Contains("System.InvalidOperationException", content);
        Assert.Contains("Message: While testing - outer problem", content);
        Assert.Contains("StackTrace:", content);
        Assert.Contains(nameof(LogWithException_WritesTypeMessageStackTraceAndInnerException), content);
        Assert.Contains("Inner Exception:", content);
        Assert.Contains("inner problem", content);
    }

    [Fact]
    public void LogWithNullException_WritesNothing()
    {
        using var file = new TempLog();

        file.Log.Log("only a message", null);

        Assert.False(File.Exists(file.Path));
    }

    [Fact]
    public void Clear_EmptiesAnExistingLog_AndIgnoresAMissingOne()
    {
        using var file = new TempLog();
        file.Log.Clear(); // no file yet
        Assert.False(File.Exists(file.Path));

        file.Log.Log("something");
        file.Log.Clear();

        Assert.True(File.Exists(file.Path));
        Assert.Equal(string.Empty, file.Content);
    }

    [Fact]
    public void LogAndClear_DoNotThrowWhileAnotherProgramHoldsTheFile()
    {
        // The log is written from catch blocks and async void handlers: an exception there would end the application.
        using var file = new TempLog();
        File.WriteAllText(file.Path, "existing" + Environment.NewLine);

        using (new FileStream(file.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            file.Log.Log("while locked");
            file.Log.Log("while locked", new InvalidOperationException("while locked"));
            file.Log.Clear();
        }

        Assert.Equal("existing" + Environment.NewLine, file.Content);

        file.Log.Log("after");
        Assert.Contains("after", file.Content);
    }

    [Fact]
    public void Log_DoesNotThrowIfThePathIsNotAFile()
    {
        using var file = new TempLog();
        Directory.CreateDirectory(file.Path);

        file.Log.Log("nowhere to go");
        file.Log.Log("nowhere to go", new InvalidOperationException("nowhere to go"));
        file.Log.Clear();
    }

    [Fact]
    public void Log_StopsWritingOnceTheFileReachesFiveMegabytes()
    {
        using var file = new TempLog();
        File.WriteAllBytes(file.Path, new byte[FileLog.MaxSizeBytes]);

        file.Log.Log("too late");
        file.Log.Log("too late", new Exception("too late"));

        Assert.Equal(FileLog.MaxSizeBytes, new FileInfo(file.Path).Length);
    }

    [Fact]
    public void NullLog_TakesEverything_AndWritesNothing()
    {
        NullLog.Instance.Log("ignored");
        NullLog.Instance.Log("ignored", new InvalidOperationException("ignored"));
    }
}

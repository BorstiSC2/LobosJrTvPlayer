global using YouTubeVideoPlayer.Infrastructure;
global using YouTubeVideoPlayer.Tests.TestSupport;
using System.Collections.Concurrent;

namespace YouTubeVideoPlayer.Tests.TestSupport;

/// <summary>Logs for the tests: one that discards everything, and <see cref="RecordingLog"/> for tests that read the log.</summary>
public static class TestLog
{
    /// <summary>For tests that do not look at the log.</summary>
    public static ILog Null => NullLog.Instance;
}

/// <summary>Keeps what is logged in memory, so a test can check it (thread-safe: lookups log from the thread pool).</summary>
public sealed class RecordingLog : ILog
{
    private readonly ConcurrentQueue<string> _entries = new();

    /// <summary>Every entry in order; a failure as "message - exception message (exception type)", like the file has it.</summary>
    public IReadOnlyList<string> Entries => _entries.ToArray();

    /// <summary>All entries, one per line.</summary>
    public string Content => string.Join(Environment.NewLine, _entries);

    public void Log(string message)
    {
        if (!string.IsNullOrWhiteSpace(message))
            _entries.Enqueue(message);
    }

    public void Log(string message, Exception? exception)
    {
        if (exception != null)
            _entries.Enqueue($"{message} - {exception.Message} ({exception.GetType().FullName})");
    }
}

using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Tests.TestSupport;

namespace YouTubeVideoPlayer.Tests.Infrastructure;

public class TaskExtensionsTests
{
    [Fact]
    public void FireAndForget_LogsAFailureWithTheGivenContext() => UiContext.Run(async () =>
    {
        var log = new RecordingLog();

        Task.FromException(new InvalidOperationException("boom")).FireAndForget(log, "Doing work failed.");
        await Async.SettleAsync();

        Assert.Contains("Doing work failed. - boom", log.Content);
    });

    [Fact]
    public void FireAndForget_TreatsCancellationAsNormalEnd() => UiContext.Run(async () =>
    {
        var log = new RecordingLog();

        Task.FromCanceled(new CancellationToken(canceled: true)).FireAndForget(log, "Should not be logged.");
        await Async.SettleAsync();

        Assert.DoesNotContain("Should not be logged.", log.Content);
    });

    [Fact]
    public void FireAndForget_DoesNotLogASuccessfulTask() => UiContext.Run(async () =>
    {
        var log = new RecordingLog();
        var completion = new TaskCompletionSource();

        completion.Task.FireAndForget(log, "Should not be logged.");
        completion.SetResult();
        await Async.SettleAsync();

        Assert.Equal(string.Empty, log.Content);
    });
}

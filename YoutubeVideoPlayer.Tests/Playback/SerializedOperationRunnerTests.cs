using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Tests.TestSupport;

namespace YouTubeVideoPlayer.Tests.Playback;

/// <summary>One playback operation at a time: a new one cancels the registered one and waits for it to end.</summary>
public class SerializedOperationRunnerTests
{
    /// <summary>An operation that runs until it is cancelled, and records that it was.</summary>
    private sealed class Blocking
    {
        private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Started { get; private set; }

        public bool WasCancelled => _cancelled.Task.IsCompleted;

        public bool Ended { get; private set; }

        public async Task<bool> RunAsync(CancellationToken cancellationToken)
        {
            Started = true;
            try
            {
                using (cancellationToken.Register(() => _cancelled.TrySetResult()))
                    await _cancelled.Task;

                cancellationToken.ThrowIfCancellationRequested();
                return false;
            }
            finally
            {
                Ended = true;
            }
        }
    }

    [Fact]
    public void ASecondOperation_CancelsTheFirst_AndStartsOnlyOnceItHasEnded() => UiContext.Run(async () =>
    {
        var runner = new SerializedOperationRunner(TestLog.Null);
        var first = new Blocking();
        var firstRun = runner.RunAsync(first.RunAsync);
        await Async.SettleAsync();
        Assert.True(first.Started);

        var firstEndedBeforeSecondStarted = false;
        var secondRun = runner.RunAsync(_ =>
        {
            firstEndedBeforeSecondStarted = first.Ended;
            return Task.FromResult(true);
        });

        Assert.True(await secondRun); // the operation's own result
        Assert.True(first.WasCancelled);
        Assert.True(firstEndedBeforeSecondStarted);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstRun);
    });

    [Fact]
    public void IsBusy_WhileAnOperationIsRegistered() => UiContext.Run(async () =>
    {
        var runner = new SerializedOperationRunner(TestLog.Null);
        Assert.False(runner.IsBusy);

        var finish = new TaskCompletionSource<bool>();
        var run = runner.RunAsync(_ => finish.Task);
        await Async.SettleAsync();
        Assert.True(runner.IsBusy);

        finish.SetResult(false);
        Assert.False(await run);
        Assert.False(runner.IsBusy);
    });

    [Fact]
    public void OverlappingCallers_NeverRunTwoOperationsAtOnce_AndOnlyOneRunsToItsEnd() => UiContext.Run(async () =>
    {
        var runner = new SerializedOperationRunner(TestLog.Null);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = 0;
        var mostAtOnce = 0;
        var cancelled = 0;
        var completed = 0;

        Task<bool> Start() => runner.RunAsync(async token =>
        {
            mostAtOnce = Math.Max(mostAtOnce, ++running);
            try
            {
                await release.Task.WaitAsync(token);
                completed++;
                return false;
            }
            catch (OperationCanceledException)
            {
                cancelled++;
                throw;
            }
            finally
            {
                running--;
            }
        });

        var runs = Enumerable.Range(1, 4).Select(_ => Start()).ToList();
        await Async.WaitUntilAsync(() => cancelled == 3 && running == 1);
        release.SetResult();

        foreach (var run in runs)
        {
            try
            {
                await run;
            }
            catch (OperationCanceledException)
            {
                // The ones that were replaced.
            }
        }

        Assert.Equal(1, mostAtOnce);
        Assert.Equal(1, completed);
        Assert.False(runner.IsBusy);
    });

    [Fact]
    public void Cancel_CancelsTheRegisteredOperation_AndRefusesNewOnes() => UiContext.Run(async () =>
    {
        var runner = new SerializedOperationRunner(TestLog.Null);
        var first = new Blocking();
        var firstRun = runner.RunAsync(first.RunAsync);
        await Async.SettleAsync();

        runner.Cancel();
        await Async.SettleAsync();
        Assert.True(first.WasCancelled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstRun);

        var ran = false;
        Assert.False(await runner.RunAsync(_ =>
        {
            ran = true;
            return Task.FromResult(true);
        }));
        Assert.False(ran);
    });

    [Fact]
    public void ACancelDuringTheWaitForThePreviousOperation_KeepsTheNewOneFromStarting() => UiContext.Run(async () =>
    {
        var runner = new SerializedOperationRunner(TestLog.Null);
        var finish = new TaskCompletionSource<bool>();
        var firstRun = runner.RunAsync(_ => finish.Task); // ignores its token, so the next call has to wait for it
        await Async.SettleAsync();

        var ran = false;
        var secondRun = runner.RunAsync(_ =>
        {
            ran = true;
            return Task.FromResult(true);
        });
        runner.Cancel();
        finish.SetResult(false);

        Assert.False(await secondRun);
        Assert.False(await firstRun);
        Assert.False(ran);
    });
}

public class SerializedOperationRunnerLogTests
{
    [Fact]
    public void AFailedPreviousOperation_IsLogged_AndDoesNotStopTheNextOne() => UiContext.Run(async () =>
    {
        var log = new RecordingLog();
        var runner = new SerializedOperationRunner(log);
        var fail = new TaskCompletionSource<bool>();
        var firstRun = runner.RunAsync(_ => fail.Task);
        await Async.SettleAsync();

        var secondRun = runner.RunAsync(_ => Task.FromResult(true));
        fail.SetException(new InvalidOperationException("lookup broke"));

        Assert.True(await secondRun);
        await Assert.ThrowsAsync<InvalidOperationException>(() => firstRun);
        Assert.Contains("Cancelling previous PlayNextAsync operation...", log.Content);
        Assert.Contains("Previous PlayNextAsync operation failed.", log.Content);
        Assert.Contains("lookup broke", log.Content);
    });
}

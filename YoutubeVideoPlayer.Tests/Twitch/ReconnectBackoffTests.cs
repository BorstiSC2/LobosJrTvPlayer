using YouTubeVideoPlayer.Twitch;

namespace YouTubeVideoPlayer.Tests.Twitch;

public class ReconnectBackoffTests
{
    [Fact]
    public void NextDelay_StartsAtTheInitialDelay_AndDoublesUpToTheMaximum()
    {
        var backoff = new ReconnectBackoff();

        var delays = Enumerable.Range(0, 7).Select(_ => backoff.NextDelay().TotalSeconds).ToList();

        Assert.Equal(new double[] { 15, 30, 60, 120, 240, 300, 300 }, delays);
        Assert.Equal(7, backoff.Failures);
    }

    [Fact]
    public void Constants_AreTheOnesTheServiceUses()
    {
        Assert.Equal(TimeSpan.FromSeconds(15), ReconnectBackoff.InitialDelay);
        Assert.Equal(TimeSpan.FromMinutes(5), ReconnectBackoff.MaxDelay);
        Assert.Equal(ReconnectBackoff.InitialDelay, TwitchChatService.ReconnectDelay);
        Assert.Equal(ReconnectBackoff.MaxDelay, TwitchChatService.MaxReconnectDelay);
    }

    [Fact]
    public void NextDelay_AfterManyFailures_StaysAtTheMaximum()
    {
        var backoff = new ReconnectBackoff();

        for (var i = 0; i < 1000; i++)
            backoff.NextDelay();

        Assert.Equal(ReconnectBackoff.MaxDelay, backoff.NextDelay());
    }

    [Fact]
    public void Reset_StartsOverAtTheInitialDelay()
    {
        var backoff = new ReconnectBackoff();
        backoff.NextDelay();
        backoff.NextDelay();
        backoff.NextDelay();

        backoff.Reset();

        Assert.Equal(0, backoff.Failures);
        Assert.Equal(ReconnectBackoff.InitialDelay, backoff.NextDelay());
        Assert.Equal(ReconnectBackoff.InitialDelay * 2, backoff.NextDelay());
    }
}

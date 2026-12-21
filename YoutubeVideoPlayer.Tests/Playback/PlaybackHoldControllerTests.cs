using Microsoft.Extensions.Time.Testing;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.Tests.Playback;

/// <summary>A hold on the next video, and the wait for it once the held video is over.</summary>
public class PlaybackHoldControllerTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly PlaybackHoldController _holds;
    private readonly NowPlaying _video = new("v1", "First", TimeSpan.FromMinutes(3));
    private int _waitingChanges;
    private int _releases;

    public PlaybackHoldControllerTests()
    {
        _holds = new PlaybackHoldController(TestLog.Null, _time);
        _holds.WaitingChanged += (_, __) => _waitingChanges++;
        _holds.Released += (_, __) => _releases++;
    }

    [Fact]
    public void AHold_BelongsToThatVideoInstance_Only()
    {
        _holds.HoldNextVideo(_video);

        Assert.True(_holds.Holds(_video));
        Assert.False(_holds.Holds(_video with { })); // the same video started again is another video
        Assert.False(_holds.Holds(null));
    }

    [Fact]
    public void AHoldForNothing_HoldsNothing()
    {
        _holds.HoldNextVideo(null);

        Assert.False(_holds.Holds(null));
    }

    [Fact]
    public void AReleaseWhileNotWaiting_OnlyDropsTheHold()
    {
        var hold = _holds.HoldNextVideo(_video);

        hold.Release();

        Assert.False(_holds.Holds(_video));
        Assert.Equal(0, _releases);
    }

    [Fact]
    public void AReleaseWhileWaiting_LetsTheNextVideoPlay_Once()
    {
        var hold = _holds.HoldNextVideo(_video);
        _holds.StartWaiting();
        Assert.True(_holds.IsWaiting);
        Assert.Equal(1, _waitingChanges);

        hold.Release();
        hold.Release();

        Assert.Equal(1, _releases);
        Assert.False(_holds.Holds(_video));
    }

    [Fact]
    public void ANewerHold_ReplacesTheOlderOne()
    {
        var older = _holds.HoldNextVideo(_video);
        var newer = _holds.HoldNextVideo(_video);
        _holds.StartWaiting();

        older.Release();
        Assert.Equal(0, _releases);

        newer.Release();
        Assert.Equal(1, _releases);
    }

    [Fact]
    public void End_DropsTheHold_AndTheWait()
    {
        var hold = _holds.HoldNextVideo(_video);
        _holds.StartWaiting();

        _holds.End();
        hold.Release();

        Assert.False(_holds.IsWaiting);
        Assert.Equal(2, _waitingChanges);
        Assert.Equal(0, _releases);

        _holds.End(); // nothing changes
        Assert.Equal(2, _waitingChanges);
    }

    [Fact]
    public void Remaining_CountsDownToTheHoldsEnd_OnlyWhileWaiting()
    {
        var hold = _holds.HoldNextVideo(_video);
        hold.Until = _time.GetUtcNow() + TimeSpan.FromSeconds(40);
        Assert.Null(_holds.Remaining); // not waiting yet

        _holds.StartWaiting();
        Assert.Equal(TimeSpan.FromSeconds(40), _holds.Remaining);

        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(TimeSpan.FromSeconds(10), _holds.Remaining);

        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(TimeSpan.Zero, _holds.Remaining);
    }

    [Fact]
    public void Remaining_IsUnknown_WithoutAnEnd()
    {
        _holds.HoldNextVideo(_video);
        _holds.StartWaiting();

        Assert.Null(_holds.Remaining);
    }

    [Fact]
    public void AHoldWithAnEnd_IsOverdue_MaxHoldOverrunAfterIt()
    {
        var hold = _holds.HoldNextVideo(_video);
        hold.Until = _time.GetUtcNow() + TimeSpan.FromMinutes(1);
        _holds.StartWaiting();

        _time.Advance(TimeSpan.FromMinutes(1) + PlaybackManager.MaxHoldOverrun);
        Assert.False(_holds.IsOverdue);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(_holds.IsOverdue);
    }

    [Fact]
    public void AHoldWithoutAnEnd_IsOverdue_MaxHoldWaitAfterTheWaitBegan()
    {
        _holds.HoldNextVideo(_video);
        _time.Advance(TimeSpan.FromMinutes(10)); // the video plays on meanwhile; that is not waiting
        _holds.StartWaiting();

        _time.Advance(PlaybackManager.MaxHoldWait);
        Assert.False(_holds.IsOverdue);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(_holds.IsOverdue);
    }

    [Fact]
    public void NothingIsOverdue_WhileNothingWaits()
    {
        _holds.HoldNextVideo(_video);
        _time.Advance(TimeSpan.FromHours(1));

        Assert.False(_holds.IsOverdue);
    }

    [Fact]
    public void AfterClose_HoldsHoldNothing_AndReleasesDoNothing()
    {
        var older = _holds.HoldNextVideo(_video);
        _holds.StartWaiting();

        _holds.Close();
        older.Release();
        var newer = _holds.HoldNextVideo(_video);
        newer.Release();

        Assert.NotNull(newer);
        Assert.Equal(0, _releases);
    }
}

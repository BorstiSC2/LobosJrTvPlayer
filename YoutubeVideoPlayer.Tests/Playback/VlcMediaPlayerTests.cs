using LibVLCSharp.Shared;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.Tests.Playback;

/// <summary>Runs against the real LibVLC natives that are copied to the test output; no network needed.</summary>
public class VlcMediaPlayerTests
{
    static VlcMediaPlayerTests() => Core.Initialize();

    [Fact]
    public void NewPlayer_IsIdle()
    {
        using var player = new VlcMediaPlayer(TestLog.Null);

        Assert.False(player.IsPlaying);
        Assert.Equal(nameof(VLCState.NothingSpecial), player.State);
        Assert.True(player.LengthMs <= 0);
        Assert.NotNull(player.MediaPlayer);
    }

    [Fact]
    public void MuteAndVolume_AreForwardedToLibVlc()
    {
        using var player = new VlcMediaPlayer(TestLog.Null);

        player.Mute = true;
        player.Volume = 30;

        Assert.Equal(player.MediaPlayer.Mute, player.Mute);
        Assert.Equal(player.MediaPlayer.Volume, player.Volume);
    }

    [Fact]
    public async Task Play_ThenStop_ReleasesTheMedia()
    {
        using var player = new VlcMediaPlayer(TestLog.Null);
        var file = Path.Combine(Path.GetTempPath(), "ytp-tests-missing-" + Guid.NewGuid().ToString("N") + ".mp4");

        player.Play(file, file + ".audio"); // a missing file only makes VLC report an error asynchronously
        player.Play(file, null);            // replaces the previous media
        player.Stop();
        player.Stop();                      // stopping twice is harmless
        await player.WhenIdleAsync();

        Assert.False(player.IsPlaying);
    }

    [Fact]
    public async Task AfterDispose_CommandsAreIgnored()
    {
        var player = new VlcMediaPlayer(TestLog.Null);

        player.Dispose();
        player.Dispose(); // idempotent
        player.Play(Path.Combine(Path.GetTempPath(), "missing.mp4"), null);
        player.Stop();
        await player.WhenIdleAsync();

        Assert.False(player.IsPlaying);
        Assert.Equal("Disposed", player.State);
        Assert.Equal(-1, player.TimeMs);
    }

    [Fact]
    public void Dispose_CanBeCalledAfterPlaying()
    {
        var player = new VlcMediaPlayer(TestLog.Null);
        player.Play(Path.Combine(Path.GetTempPath(), "missing.mp4"), null);

        player.Dispose();
    }

    [Fact]
    public void MissingFile_RaisesEncounteredErrorOrEndReached()
    {
        using var player = new VlcMediaPlayer(TestLog.Null);
        using var finished = new ManualResetEventSlim();
        player.EncounteredError += (_, _) => finished.Set();
        player.EndReached += (_, _) => finished.Set();

        player.Play(Path.Combine(Path.GetTempPath(), "ytp-tests-missing.mp4"), null);

        Assert.True(finished.Wait(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void VlcsOwnErrors_AreKeptForTheLog()
    {
        using var player = new VlcMediaPlayer(TestLog.Null);
        using var finished = new ManualResetEventSlim();
        player.EncounteredError += (_, _) => finished.Set();
        player.EndReached += (_, _) => finished.Set();

        // (VLC may log warnings while it starts, e.g. on a machine without a sound device such as the CI runner.)
        // Starting somewhere in the file must not get in the way of the error either.
        player.Play(Path.Combine(Path.GetTempPath(), "ytp-tests-missing.mp4"), null, TimeSpan.FromMinutes(50));

        // The messages are in when the event arrives (VLC sends them a few ms after the event; the player waits for them).
        Assert.True(finished.Wait(TimeSpan.FromSeconds(10)));
        var log = player.RecentLog();
        Assert.NotEmpty(log);
        Assert.Contains(log, line => line.Contains("Error") && line.Contains("ytp-tests-missing.mp4"));
        Assert.True(log.Length <= VlcMediaPlayer.RecentLogSize);
    }
}

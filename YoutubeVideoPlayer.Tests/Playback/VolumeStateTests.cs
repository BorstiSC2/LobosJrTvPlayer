using NSubstitute;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.Tests.Playback;

/// <summary>The user's volume and mute choice, set on the player and put back when the player resets it.</summary>
public class VolumeStateTests
{
    private readonly IMediaPlayer _player = Substitute.For<IMediaPlayer>();
    private readonly VolumeState _volume;
    private int _changes;

    public VolumeStateTests()
    {
        _volume = new VolumeState(_player);
        _volume.Changed += (_, __) => _changes++;
    }

    [Fact]
    public void StartsAtFullVolume_NotMuted()
    {
        Assert.Equal(100, _volume.Volume);
        Assert.False(_volume.IsMuted);
    }

    [Fact]
    public void AChange_IsClamped_SetOnThePlayer_AndReported()
    {
        _volume.Volume = 55;
        Assert.Equal(55, _volume.Volume);
        _player.Received(1).Volume = 55;

        _volume.Adjust(-80);
        Assert.Equal(0, _volume.Volume);
        _player.Received(1).Volume = 0;

        _volume.Volume = 250;
        Assert.Equal(100, _volume.Volume);
        Assert.Equal(3, _changes);
    }

    [Fact]
    public void TheSameValue_IsNoChange()
    {
        _volume.Adjust(+5); // already at 100
        _volume.IsMuted = false;

        Assert.Equal(0, _changes);
        _player.DidNotReceive().Volume = Arg.Any<int>();
        _player.DidNotReceive().Mute = Arg.Any<bool>();
    }

    [Fact]
    public void ToggleMute_MutesAndUnmutes_ThePlayer()
    {
        _volume.ToggleMute();
        Assert.True(_volume.IsMuted);
        _player.Received(1).Mute = true;

        _volume.ToggleMute();
        Assert.False(_volume.IsMuted);
        _player.Received(1).Mute = false;
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void Reapply_PutsTheChoiceBackOnThePlayer_WithoutReportingAChange()
    {
        _volume.Volume = 40;
        _volume.IsMuted = true;
        _player.ClearReceivedCalls();
        _changes = 0;

        _volume.Reapply();

        _player.Received(1).Volume = 40;
        _player.Received(1).Mute = true;
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void TheBackgroundFactor_LowersThePlayer_NotTheUsersChoice()
    {
        _volume.Volume = 80;
        _changes = 0;

        _volume.BackgroundFactor = 0.3;

        _player.Received(1).Volume = 24;
        Assert.Equal(80, _volume.Volume);
        Assert.Equal(0, _changes);

        // A new media and a change by the user keep it.
        _player.ClearReceivedCalls();
        _volume.Reapply();
        _player.Received(1).Volume = 24;
        _volume.Volume = 50;
        _player.Received(1).Volume = 15;

        _volume.BackgroundFactor = 1;
        _player.Received(1).Volume = 50;
    }
}

using Microsoft.Extensions.Time.Testing;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.Tests.Twitch;

public class ViewerCooldownTests
{
    private static readonly ChatUser Anna = new("1", "anna", "Anna");
    private static readonly ChatUser Ben = new("2", "ben", "Ben");

    private readonly FakeTimeProvider _time = new();

    [Fact]
    public void OnlyTheViewerItWasStartedFor_HasToWait_ForItsLength()
    {
        var cooldown = new ViewerCooldown(TimeSpan.FromHours(1), _time);
        Assert.Equal(TimeSpan.Zero, cooldown.Remaining(Anna));

        cooldown.Start(Anna);
        Assert.Equal(TimeSpan.FromHours(1), cooldown.Remaining(Anna));
        Assert.Equal(TimeSpan.Zero, cooldown.Remaining(Ben));

        _time.Advance(TimeSpan.FromMinutes(59));
        Assert.Equal(TimeSpan.FromMinutes(1), cooldown.Remaining(Anna));

        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(TimeSpan.Zero, cooldown.Remaining(Anna)); // never negative
    }

    [Fact]
    public void ARenamedViewer_StillHasToWait()
    {
        var cooldown = new ViewerCooldown(TimeSpan.FromHours(1), _time);
        cooldown.Start(Anna);

        Assert.Equal(TimeSpan.FromHours(1), cooldown.Remaining(Anna with { Login = "anna2", DisplayName = "Anna2" }));
    }

    [Fact]
    public void ViewersWhoseCooldownIsOver_AreForgotten()
    {
        var cooldown = new ViewerCooldown(TimeSpan.FromHours(1), _time);
        cooldown.Start(Anna);
        _time.Advance(TimeSpan.FromHours(1));

        cooldown.Start(Ben);

        Assert.Equal(1, cooldown.Count);
        Assert.Equal(TimeSpan.FromHours(1), cooldown.Remaining(Ben));
    }

    [Fact]
    public void ALengthOfZero_TurnsItOff()
    {
        var cooldown = new ViewerCooldown(TimeSpan.Zero, _time);
        cooldown.Start(Anna);

        Assert.Equal(TimeSpan.Zero, cooldown.Remaining(Anna));
        Assert.Equal(0, cooldown.Count);
    }
}

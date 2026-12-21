using System.Windows.Forms;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Tests.TestSupport;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.Twitch.Voting;
using YouTubeVideoPlayer.UI;

namespace YouTubeVideoPlayer.Tests.UI;

/// <summary>The rules behind the window that need no window: the bottom left, the swap text, shortcuts, status texts.</summary>
public class WindowRulesTests
{
    private static VoteDisplay Vote(int options) => new(
        VoteKind.NextVideo,
        Enumerable.Range(1, options).Select(i => new VoteDisplayOption($"{i}", $"Video {i}", $"!vote {i}", 0)).ToList(),
        TimeSpan.FromSeconds(30));

    [Fact]
    public void StatusText_KeepsTheCardAway_AndWaitsForItToGo()
    {
        var overlay = new BottomLeftOverlay();
        overlay.SetStatus("Loading next video...", null);

        Assert.False(overlay.ShouldShowCard(due: true, canShow: true, cardShowing: true, stripVisible: false));
        Assert.False(overlay.CanApplyStrip(cardVisible: true)); // the card fades out first
        Assert.True(overlay.CanApplyStrip(cardVisible: false));
    }

    [Fact]
    public void BlankStatus_IsNoStatus()
    {
        var overlay = new BottomLeftOverlay();
        overlay.SetStatus("   ", null);

        Assert.Equal(string.Empty, overlay.StatusText);
        Assert.True(overlay.CanApplyStrip(cardVisible: true)); // an empty strip may always be applied
    }

    [Fact]
    public void WithoutAVote_TheCardWaitsForTheStripToGo()
    {
        var overlay = new BottomLeftOverlay();

        Assert.False(overlay.ShouldShowCard(due: true, canShow: true, cardShowing: false, stripVisible: true));
        Assert.True(overlay.ShouldShowCard(due: true, canShow: true, cardShowing: false, stripVisible: false));
        Assert.False(overlay.ShouldShowCard(due: false, canShow: true, cardShowing: true, stripVisible: false));
        Assert.False(overlay.ShouldShowCard(due: true, canShow: false, cardShowing: true, stripVisible: false));
    }

    [Fact]
    public void DuringAVote_ACardThatIsUpStays_ButNoneComesUp()
    {
        var overlay = new BottomLeftOverlay();
        overlay.SetVotes(new VoteDisplay?[] { null, Vote(3) });

        Assert.True(overlay.VoteRunning);
        Assert.True(overlay.ShouldShowCard(due: true, canShow: true, cardShowing: true, stripVisible: false));
        Assert.False(overlay.ShouldShowCard(due: true, canShow: true, cardShowing: false, stripVisible: false));
    }

    [Fact]
    public void AVoteStillLookingUpItsOptions_KeepsTheTickerThatIsUp()
    {
        var overlay = new BottomLeftOverlay();
        overlay.SetVotes(new VoteDisplay?[] { Vote(3) });
        var ticker = overlay.Ticker;
        Assert.NotNull(ticker);

        overlay.SetVotes(new VoteDisplay?[] { Vote(0) }); // the next vote, its options not known yet
        Assert.True(overlay.VoteRunning);
        Assert.Same(ticker, overlay.Ticker);

        overlay.SetVotes(new VoteDisplay?[] { null });
        Assert.False(overlay.VoteRunning);
        Assert.Null(overlay.Ticker);
    }

    [Fact]
    public void AutoSwapInterval_IsDaysPlusHours_AndNeverZero()
    {
        Assert.Equal(TimeSpan.FromHours(50), AutoSwapText.Interval(2, 2));
        Assert.Null(AutoSwapText.Interval(0, 0));
        Assert.Equal((2m, 2m), AutoSwapText.Split(TimeSpan.FromHours(50)));
        Assert.Equal((0m, 1m), AutoSwapText.Split(TimeSpan.FromHours(1)));
    }

    [Fact]
    public void AutoSwapText_ExplainsWhyItCannotSwap()
    {
        var rotation = Substitute.For<IPlaylistRotation>();
        Assert.Equal(("Add a second playlist to swap playlists automatically.", false), AutoSwapText.Describe(rotation));

        rotation.CanAutoSwap.Returns(true);
        Assert.Equal(("Off: the playlist only changes when you switch it.", false), AutoSwapText.Describe(rotation));

        rotation.AutoSwapEnabled.Returns(true);
        rotation.GetSwapCandidates().Returns(Array.Empty<PlaylistInfo>());
        Assert.True(AutoSwapText.Describe(rotation).IsWarning);
    }

    [Fact]
    public void Shortcuts_RunTheActionOfTheirKey()
    {
        var pressed = new List<string>();
        var shortcuts = new KeyboardShortcuts()
            .On(() => pressed.Add("louder"), Keys.Oemplus, Keys.Add)
            .On(() => pressed.Add("mute"), Keys.M);

        Assert.True(shortcuts.Handle(Keys.Add));
        Assert.True(shortcuts.Handle(Keys.M));
        Assert.False(shortcuts.Handle(Keys.Q));
        Assert.Equal(new[] { "louder", "mute" }, pressed);
    }

    [Theory]
    [InlineData(true, 80, "\U0001F507")]
    [InlineData(false, 0, "\U0001F507")]
    [InlineData(false, 49, "\U0001F509")]
    [InlineData(false, 50, "\U0001F50A")]
    public void MuteButton_ShowsTheVolume(bool muted, int volume, string expected) =>
        Assert.Equal(expected, ControlBar.MuteSymbol(muted, volume));

    [Fact]
    public void TwitchStatus_AsksForASignInOnlyWithTheAppsSignIn()
    {
        Assert.Equal(("Twitch: off", false), TwitchStatusText.For(null));

        var twitch = Substitute.For<ITwitchConnection>();
        twitch.VodChannel.Returns("borsti__");
        twitch.BotLogin.Returns("bot");
        twitch.State.Returns(TwitchConnectionState.Connected);
        Assert.Equal(("Twitch: connected to #borsti__ as bot", false), TwitchStatusText.For(twitch));

        twitch.State.Returns(TwitchConnectionState.LoginFailed);
        Assert.Equal(("Twitch: login failed (check the token)", false), TwitchStatusText.For(twitch));

        twitch.UsesAppSignIn.Returns(true);
        Assert.Equal(("Twitch: login failed – click here to sign in", true), TwitchStatusText.For(twitch));
    }

    [Fact]
    public async Task BatchUpdate_GoesOnAfterAFailure_AndSkipsRemovedPlaylists()
    {
        using var setup = new PlaylistSetup()
            .WithPlaylist(PlaylistSetup.IdA, "A").WithCache(PlaylistSetup.IdA, "a1")
            .WithPlaylist(PlaylistSetup.IdB, "B").WithCache(PlaylistSetup.IdB, "b1")
            .WithPlaylist(PlaylistSetup.IdC, "C").WithCache(PlaylistSetup.IdC, "c1")
            .OnYouTube(PlaylistSetup.IdA, "a1", "a2");
        var library = Substitute.For<IPlaylistLibrary>();
        var manager = setup.Create();
        await manager.InitializeAsync();
        var playlists = manager.Playlists.ToList();
        library.Contains(Arg.Any<string>()).Returns(call => call.ArgAt<string>(0) != PlaylistSetup.IdC);
        library.UpdateAsync(PlaylistSetup.IdA).Returns(new PlaylistUpdateResult("A", 1, 0, 2));
        library.UpdateAsync(PlaylistSetup.IdB).ThrowsAsync(new InvalidOperationException("offline"));
        var started = new List<int>();
        var finished = new List<string>();

        var result = await PlaylistBatchUpdater.UpdateAsync(TestLog.Null, 
            library, playlists, (number, _) => started.Add(number), playlist => finished.Add(playlist.Title));

        Assert.Equal(new[] { 1, 2 }, started);
        Assert.Equal(new[] { "A", "B" }, finished);
        Assert.Equal(new[] { "B: offline" }, result.Failures);
        Assert.Equal("Updated 1 playlist(s): +1 / −0 videos.", result.Summary);
    }
}

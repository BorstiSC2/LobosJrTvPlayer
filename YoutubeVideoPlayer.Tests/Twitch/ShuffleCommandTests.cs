using NSubstitute;
using NSubstitute.ExceptionExtensions;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Tests.TestSupport;
using YouTubeVideoPlayer.Twitch.Commands;

namespace YouTubeVideoPlayer.Tests.Twitch;

/// <summary><c>!shuffle</c>; what all three on/off commands have in common is in <see cref="SwitchCommandTests"/>.</summary>
public class ShuffleCommandTests
{
    private static IShuffleControl Control(bool shuffled, string? title = "Lets Play", bool canChange = true)
    {
        var control = Substitute.For<IShuffleControl>();
        control.IsShuffled.Returns(shuffled);
        control.PlaylistTitle.Returns(title);
        control.CanChangeShuffle.Returns(canChange);
        control.When(c => c.SetShuffled(Arg.Any<bool>())).Do(call => control.IsShuffled.Returns(call.Arg<bool>()));
        return control;
    }

    private static Task<string?> RunAsync(IShuffleControl control, string text) =>
        new ShuffleCommand(TestLog.Null, control, TimeSpan.Zero).ExecuteAsync(Chat.Command(text, moderator: true));

    [Theory]
    [InlineData(true, "Shuffle is ON for \"Lets Play\": the videos play in random order.")]
    [InlineData(false, "Shuffle is OFF for \"Lets Play\": the videos play in playlist order.")]
    public async Task WithoutAnArgument_SaysWhetherThePlaylistIsShuffled_AndChangesNothing(bool shuffled, string expected)
    {
        var control = Control(shuffled);

        Assert.Equal(expected, await RunAsync(control, "!shuffle"));
        control.DidNotReceiveWithAnyArgs().SetShuffled(default);
    }

    [Fact]
    public async Task WithoutPlaylistTitle_SaysTheCurrentPlaylist()
    {
        Assert.Equal(
            "Shuffle is OFF for the current playlist: the videos play in playlist order.",
            await RunAsync(Control(false, title: " "), "!shuffle"));
    }

    [Theory]
    [InlineData(true, "!shuffle off", "Shuffle is now OFF for \"Lets Play\": the videos play in playlist order.")]
    [InlineData(false, "!shuffle on", "Shuffle is now ON for \"Lets Play\": the videos play in random order.")]
    public async Task OnAndOff_ChangeTheOrder_AndPostTheNewStatus(bool before, string text, string expected)
    {
        var control = Control(before);

        Assert.Equal(expected, await RunAsync(control, text));
        control.Received(1).SetShuffled(!before);
    }

    [Theory]
    [InlineData("!shuffle", "All playlists are mixed, so the videos play in random order.")]
    [InlineData("!shuffle on", "All playlists are mixed, so the videos always play in random order. Select a single playlist in the app to change that.")]
    [InlineData("!shuffle off", "All playlists are mixed, so the videos always play in random order. Select a single playlist in the app to change that.")]
    public async Task ForAllPlaylistsCombined_ChangesNothing_AndTellsOnlyAModeratorWhereToChangeIt(string text, string expected)
    {
        var control = Control(true, title: null, canChange: false);

        Assert.Equal(expected, await RunAsync(control, text));
        control.DidNotReceiveWithAnyArgs().SetShuffled(default);
    }

    [Fact]
    public async Task WhenSavingFails_SaysSoInsteadOfClaimingASuccess()
    {
        var control = Substitute.For<IShuffleControl>();
        control.IsShuffled.Returns(true);
        control.CanChangeShuffle.Returns(true);
        control.When(c => c.SetShuffled(false)).Throw(new IOException("disk full"));

        Assert.Equal("The shuffle setting could not be changed.", await RunAsync(control, "!shuffle off"));
    }
}

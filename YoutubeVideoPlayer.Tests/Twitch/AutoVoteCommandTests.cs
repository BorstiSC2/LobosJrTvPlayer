using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Tests.TestSupport;
using YouTubeVideoPlayer.Twitch.Commands;
using YouTubeVideoPlayer.Twitch.Voting;
using YouTubeVideoPlayer.YouTube;

namespace YouTubeVideoPlayer.Tests.Twitch;

/// <summary><c>!autovote</c>; what all three on/off commands have in common is in <see cref="SwitchCommandTests"/>.</summary>
public class AutoVoteCommandTests
{
    private const string On = "Autovote is ON: a vote for the next video starts 400 seconds before the current video ends.";
    private const string Off = "Autovote is OFF: no vote starts by itself.";

    private static IAutoVoteControl Control(bool enabled, TimeSpan? leadTime = null)
    {
        var control = Substitute.For<IAutoVoteControl>();
        control.Enabled = enabled; // a substitute property keeps what is set
        control.LeadTime.Returns(leadTime ?? AutoVoteManager.DefaultLeadTime);
        return control;
    }

    private static Task<string?> RunAsync(IAutoVoteControl control, string text) =>
        new AutoVoteCommand(TestLog.Null, control, TimeSpan.Zero).ExecuteAsync(Chat.Command(text, moderator: true));

    [Theory]
    [InlineData(90, "90 seconds")]
    [InlineData(60, "1 minute")]
    [InlineData(600, "10 minutes")]
    public async Task TheStatus_NamesTheConfiguredLeadTime(int seconds, string expected)
    {
        var reply = await RunAsync(Control(true, TimeSpan.FromSeconds(seconds)), "!autovote");

        Assert.Equal($"Autovote is ON: a vote for the next video starts {expected} before the current video ends.", reply);
    }

    [Theory]
    [InlineData(true, On)]
    [InlineData(false, Off)]
    public async Task WithoutAnArgument_ReportsTheCurrentValue_WithoutChangingIt(bool enabled, string expected)
    {
        var control = Control(enabled);

        Assert.Equal(expected, await RunAsync(control, "!autovote"));
        Assert.Equal(enabled, control.Enabled);
    }

    [Fact]
    public async Task OnAndOff_SwitchIt_AndPostTheNewValue()
    {
        var control = Control(false);

        var on = await RunAsync(control, "!autovote on");
        Assert.True(control.Enabled);
        Assert.Equal("Autovote is now ON: a vote for the next video starts 400 seconds before the current video ends.", on);

        var off = await RunAsync(control, "!autovote off");
        Assert.False(control.Enabled);
        Assert.Equal("Autovote is now OFF: no vote starts by itself.", off);
    }

    [Fact]
    public void TheAutoVoteManager_ImplementsTheControl_AndAnnouncesEveryChange() => UiContext.Run(() =>
    {
        var chat = Chat.Channel(out _);
        var votes = new SkipVoteManager(TestLog.Null, 
            chat, Substitute.For<IPlaybackControl>(), Substitute.For<IVideoSource>(), Substitute.For<IYouTubeService>(),
            TimeSpan.FromMinutes(2), SkipVoteManager.OptionCount, new FakeTimeProvider());
        using var autoVote = new AutoVoteManager(TestLog.Null, chat, Substitute.For<IPlaybackControl>(), votes, new FakeTimeProvider());
        IAutoVoteControl control = autoVote;
        var raised = 0;
        autoVote.EnabledChanged += (_, _) => raised++;

        control.Enabled = true;
        control.Enabled = true; // no change, no event
        control.Enabled = false;

        Assert.Equal(2, raised);
        votes.Dispose();
    });
}

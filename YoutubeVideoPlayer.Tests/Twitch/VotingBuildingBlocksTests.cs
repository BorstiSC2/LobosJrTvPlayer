using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using YouTubeVideoPlayer.Tests.TestSupport;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.Twitch.Commands;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.Tests.Twitch;

/// <summary>The parts both chat votes are built from: formatting, ballots, the countdown and the registry.</summary>
public class VotingBuildingBlocksTests
{
    [Theory]
    [InlineData(30, "30 seconds")]
    [InlineData(60, "1 minute")]
    [InlineData(90, "90 seconds")]
    [InlineData(300, "5 minutes")]
    public void Duration_WholeMinutesAsMinutes(int seconds, string expected) =>
        Assert.Equal(expected, VoteFormat.Duration(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(65.2, "1:06")]
    [InlineData(0, "0:00")]
    [InlineData(-5, "0:00")]
    public void TimeLeft_RoundsUp_AndIsNeverNegative(double seconds, string expected) =>
        Assert.Equal(expected, VoteFormat.TimeLeft(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(45, "45 seconds")]
    [InlineData(61, "2 minutes")]
    [InlineData(60, "1 minute")]
    public void Wait_RoundsUpToWholeMinutes(int seconds, string expected) =>
        Assert.Equal(expected, VoteFormat.Wait(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Shorten_CutsLongTitlesWithAnEllipsis()
    {
        var shortened = VoteFormat.Shorten(new string('x', 100));

        Assert.Equal(VoteFormat.MaxTitleLength, shortened.Length);
        Assert.EndsWith("…", shortened);
        Assert.Equal("Short", VoteFormat.Shorten("Short"));
    }

    [Fact]
    public void Count_UsesTheSingularForOne()
    {
        Assert.Equal("1 vote", VoteFormat.Count(1, "vote"));
        Assert.Equal("0 votes", VoteFormat.Count(0, "vote"));
        Assert.Equal("3 !skip votes", VoteFormat.Count(3, "!skip vote"));
    }

    [Fact]
    public void BallotBox_KeepsOneBallotPerViewer()
    {
        var box = new BallotBox<int>();

        Assert.True(box.Cast("anna", 1));
        Assert.True(box.Cast("ben", 1));
        Assert.False(box.Cast("anna", 1)); // the same ballot again changes nothing
        Assert.True(box.Cast("anna", 2)); // a new choice replaces the old one

        Assert.Equal(2, box.Count);
        Assert.Equal(1, box.CountOf(1));
        Assert.Equal(1, box.CountOf(2));
    }

    [Fact]
    public void ChatUser_IsKeyedByUserId_ElseByLogin()
    {
        Assert.Equal("42", ChatUser.From(Chat.Command("!vote 1", user: "anna", userId: "42")).Key);
        Assert.Equal("anna", ChatUser.KeyOf(null, "anna"));
        Assert.Equal("anna", ChatUser.KeyOf("", "anna"));
    }

    [Theory]
    [InlineData("2", 2)]
    [InlineData("#3", 3)]
    [InlineData("1)", 1)]
    [InlineData("2.", 2)]
    public void VoteCommand_ReadsTheOptionNumber(string argument, int expected)
    {
        Assert.True(VoteCommand.TryParseOption(argument, out var option));
        Assert.Equal(expected, option);
    }

    [Fact]
    public void VoteCommand_IgnoresWhatIsNoNumber() => Assert.False(VoteCommand.TryParseOption("two", out _));

    [Fact]
    public void IsEnding_AfterTheWarning_OrFromHalfwayForShortVotes()
    {
        Assert.True(VoteCountdown.IsEnding(warned: true, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1)));
        Assert.False(VoteCountdown.IsEnding(warned: false, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(10)));
        Assert.True(VoteCountdown.IsEnding(warned: false, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(15)));
        Assert.False(VoteCountdown.IsEnding(warned: false, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(16)));
    }

    [Fact]
    public void Countdown_WarnsHalfwayThroughLongVotes() => UiContext.Run(async () =>
    {
        var time = new FakeTimeProvider();
        var warnings = new List<TimeSpan>();
        var countdown = VoteCountdown.RunAsync(TimeSpan.FromMinutes(2), time, left =>
        {
            warnings.Add(left);
            return Task.CompletedTask;
        }, CancellationToken.None);

        time.Advance(TimeSpan.FromSeconds(59));
        await Async.SettleAsync();
        Assert.Empty(warnings);

        time.Advance(TimeSpan.FromSeconds(1));
        await Async.SettleAsync();
        Assert.Equal(new[] { TimeSpan.FromMinutes(1) }, warnings);
        Assert.False(countdown.IsCompleted);

        time.Advance(TimeSpan.FromMinutes(1));
        await Async.SettleAsync();
        Assert.True(countdown.IsCompletedSuccessfully);
    });

    [Fact]
    public void Countdown_GivesShortVotesNoWarning() => UiContext.Run(async () =>
    {
        var time = new FakeTimeProvider();
        var warned = false;
        var countdown = VoteCountdown.RunAsync(TimeSpan.FromSeconds(45), time, _ =>
        {
            warned = true;
            return Task.CompletedTask;
        }, CancellationToken.None);

        time.Advance(TimeSpan.FromSeconds(45));
        await Async.SettleAsync();

        Assert.True(countdown.IsCompletedSuccessfully);
        Assert.False(warned);
    });

    [Fact]
    public void Guard_EndsTheSession_OnlyWhenTheVoteFails() => UiContext.Run(async () =>
    {
        var ended = 0;

        await VoteCountdown.GuardAsync(() => throw new OperationCanceledException(), () => ended++);
        Assert.Equal(0, ended);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => VoteCountdown.GuardAsync(() => throw new InvalidOperationException(), () => ended++));
        Assert.Equal(1, ended);
    });

    [Fact]
    public void Registry_AsksTheSkipVoteFirst()
    {
        var next = Substitute.For<INextVideoVote>();
        var skip = Substitute.For<ISkipVote>();
        var mod = new ChatUser("1", "mod", "Mod");
        skip.Cancel(mod).Returns("skip vote cancelled");
        skip.DescribeForChat().Returns((string?)null);
        next.DescribeForChat().Returns("next video vote");
        var registry = new VoteRegistry(next, skip);

        Assert.Equal("skip vote cancelled", registry.Cancel(mod));
        Assert.Equal("next video vote", registry.DescribeForChat());
        Assert.Equal(new IVoteDisplay[] { skip, next }, registry.Displays);

        Assert.False(registry.IsAnyRunning);
        skip.IsRunning.Returns(true);
        Assert.True(registry.IsAnyRunning);
    }

    [Fact]
    public void Registry_WithoutASkipVote_CancelsTheNextVideoVote()
    {
        var next = Substitute.For<INextVideoVote>();
        var mod = new ChatUser("1", "mod", "Mod");
        next.Cancel(mod).Returns("cancelled");
        next.IsRunning.Returns(true);
        var registry = new VoteRegistry(next, null);

        Assert.Equal("cancelled", registry.Cancel(mod));
        Assert.True(registry.IsAnyRunning);
        Assert.Single(registry.Displays);
    }
}

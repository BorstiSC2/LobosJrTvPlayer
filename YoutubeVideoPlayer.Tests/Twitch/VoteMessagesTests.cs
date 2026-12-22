using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.Tests.Twitch;

/// <summary>What the bot says about the votes (<see cref="VoteSkipMessages"/>, <see cref="NextVideoVoteMessages"/>).</summary>
public class VoteMessagesTests
{
    private const string Dash = "–";
    private const int TwitchMessageLimit = 500;
    private const int YouTubeTitleLimit = 100;
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Fact]
    public void TheAnnouncement_NamesTheVotesNeeded_ButNotHowTheyWereWorkedOut()
    {
        var message = VoteSkipMessages.Announcement("Anna", "Boring video", 3, 2 * Minute);

        Assert.Equal(
            "Anna wants to skip \"Boring video\"! Type !skip or !stay. Skipping needs a majority and at least 3 !skip votes. Voting ends in 2 minutes.",
            message);
        Assert.DoesNotContain("%", message);
        Assert.DoesNotContain("chatters", message);
    }

    [Theory]
    [InlineData(3, 1, "!skip is in the lead")]
    [InlineData(1, 3, "!stay is in the lead")]
    [InlineData(2, 2, "It's a tie so far")]
    public void TheHalfwayReminderOfASkipVote_SaysWhoLeads_WithoutCounts(int skip, int stay, string standing) =>
        Assert.Equal(
            $"1 minute left to vote on skipping \"Boring video\"! {standing} {Dash} type !skip or !stay.",
            VoteSkipMessages.HalfwayReminder(Minute, "Boring video", skip, stay));

    [Theory]
    [InlineData("No votes yet")]
    [InlineData("In the lead: \"A\"", "A")]
    [InlineData("Tied for the lead: \"A\" and \"B\"", "A", "B")]
    [InlineData("Tied for the lead: \"A\", \"B\" and \"C\"", "A", "B", "C")]
    public void TheHalfwayReminder_NamesOnlyTheVideosInTheLead(string standing, params string[] leaders) =>
        Assert.Equal(
            $"1 minute left! {standing} {Dash} vote with !vote 1-3.",
            NextVideoVoteMessages.HalfwayReminder(Minute, leaders, 3));

    [Fact]
    public void TheHalfwayReminder_NamesFullTitles_AndStillFitsIntoOneMessage()
    {
        var titles = new[] { 'a', 'b', 'c' }.Select(c => new string(c, YouTubeTitleLimit)).ToArray();

        var message = NextVideoVoteMessages.HalfwayReminder(TimeSpan.FromSeconds(899), titles, 3);

        Assert.All(titles, title => Assert.Contains($"\"{title}\"", message));
        Assert.True(message.Length <= TwitchMessageLimit, $"{message.Length} characters");
    }

    [Theory]
    [InlineData(false, "It's a tie! Randomly picked: \"A\"! Playing it now.")]
    [InlineData(true, "It's a tie! Randomly picked: \"A\"! It plays after the current video.")]
    public void ATie_IsAnnouncedWithoutNumbers(bool afterCurrent, string expected) =>
        Assert.Equal(expected, NextVideoVoteMessages.Tie("A", afterCurrent));
}

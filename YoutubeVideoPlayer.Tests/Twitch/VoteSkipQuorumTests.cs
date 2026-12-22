using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.Tests.Twitch;

public class VoteSkipQuorumTests
{
    [Theory]
    [InlineData(0, 2)]     // nobody chatted: still never one viewer alone
    [InlineData(1, 2)]
    [InlineData(2.5, 2)]   // 1.875 rounds up
    [InlineData(4, 3)]
    [InlineData(5, 4)]     // 3.75 rounds up
    [InlineData(8, 6)]
    public void RequiredVotes_AreTheShareOfTheAverage_RoundedUp_AtLeastTwo(double average, int expected) =>
        Assert.Equal(expected, new VoteSkipQuorum(75).RequiredVotes(average));

    [Theory]
    [InlineData(0, 100, 2)]      // 1 %
    [InlineData(250, 100, 100)]  // 100 %
    public void ThePercentage_IsKeptBetween1And100(int percent, double average, int expected) =>
        Assert.Equal(expected, new VoteSkipQuorum(percent).RequiredVotes(average));
}

using System;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>How many <c>!skip</c> votes a <c>!voteskip</c> vote needs (besides more <c>!skip</c> than <c>!stay</c>).</summary>
    public interface IVoteSkipQuorum
    {
        /// <summary>The share of the average chatters in percent, as the announcement names it.</summary>
        int Percent { get; }

        /// <summary>The number of <c>!skip</c> votes needed with the given average of unique chatters.</summary>
        int RequiredVotes(double averageChatters);
    }

    /// <summary>
    /// A share of the average unique chatters, rounded up, but never fewer than <see cref="MinimumVotes"/>: however quiet
    /// the chat is, nobody skips a video alone.
    /// </summary>
    public sealed class VoteSkipQuorum : IVoteSkipQuorum
    {
        /// <summary>The fewest <c>!skip</c> votes that can skip a video. Not a setting: it always applies.</summary>
        public const int MinimumVotes = 2;

        /// <param name="percent">The share of the average chatters (1-100) that has to vote <c>!skip</c>.</param>
        public VoteSkipQuorum(int percent) => Percent = Math.Clamp(percent, 1, 100);

        public int Percent { get; }

        public int RequiredVotes(double averageChatters) =>
            Math.Max(MinimumVotes, (int)Math.Ceiling(Math.Round(averageChatters * Percent / 100.0, 6)));
    }
}

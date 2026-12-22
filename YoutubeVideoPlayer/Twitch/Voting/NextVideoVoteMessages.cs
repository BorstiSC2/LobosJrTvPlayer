using System;
using System.Collections.Generic;
using System.Linq;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>
    /// What the bot says while the chat votes for a video and when the vote is over. Videos are named by their titles, not
    /// by their numbers, so no message strings numbers together.
    /// </summary>
    internal static class NextVideoVoteMessages
    {
        /// <param name="leaders">
        /// The titles of the options with the most votes (several if they are tied), empty without votes. They are not cut
        /// off: three titles of YouTube's longest length (100 characters) fit into a chat message.
        /// </param>
        /// <param name="optionCount">How many options the vote has.</param>
        public static string HalfwayReminder(TimeSpan left, IReadOnlyList<string> leaders, int optionCount) =>
            $"{VoteFormat.Duration(left)} left! {Standing(leaders)} – vote with !vote 1-{optionCount}.";

        public static string NobodyVoted(string pick, bool afterCurrent) =>
            $"Nobody voted – randomly picked: \"{VoteFormat.Shorten(pick)}\"! {Plays(afterCurrent)}";

        public static string Tie(string pick, bool afterCurrent) =>
            $"It's a tie! Randomly picked: \"{VoteFormat.Shorten(pick)}\"! {Plays(afterCurrent)}";

        public static string Winner(string winner, int votes, int totalVotes, bool afterCurrent) =>
            $"Voting ended: \"{VoteFormat.Shorten(winner)}\" wins with {votes} of {VoteFormat.Count(totalVotes, "vote")}! {Plays(afterCurrent)}";

        private static string Standing(IReadOnlyList<string> leaders) => leaders.Count switch
        {
            0 => "No votes yet",
            1 => $"In the lead: \"{leaders[0]}\"",
            _ => $"Tied for the lead: {string.Join(", ", leaders.SkipLast(1).Select(title => $"\"{title}\""))} and \"{leaders[^1]}\""
        };

        private static string Plays(bool afterCurrent) => afterCurrent ? "It plays after the current video." : "Playing it now.";
    }
}

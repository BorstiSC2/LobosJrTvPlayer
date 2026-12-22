using System;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>
    /// What the bot says about a <c>!voteskip</c> vote. Short and in plain words: the votes needed are named, not how they
    /// were worked out, and the chat is told who leads instead of the counts.
    /// </summary>
    internal static class VoteSkipMessages
    {
        public static string Announcement(string starter, string title, int required, TimeSpan duration) =>
            $"{starter} wants to skip \"{VoteFormat.Shorten(title)}\"! Type !skip or !stay. " +
            $"{Needed(required)} Voting ends in {VoteFormat.Duration(duration)}.";

        public static string HalfwayReminder(TimeSpan left, string title, int skip, int stay) =>
            $"{VoteFormat.Duration(left)} left to vote on skipping \"{VoteFormat.Shorten(title)}\"! " +
            $"{Standing(skip, stay)} – type !skip or !stay.";

        /// <summary>What <c>!voteinfo</c> says while the vote runs.</summary>
        public static string Info(string title, int skip, int stay, int required, TimeSpan left) =>
            $"Vote to skip \"{VoteFormat.Shorten(title)}\": {Standing(skip, stay)}. " +
            $"{Needed(required)} {VoteFormat.TimeLeft(left)} left.";

        public static string Skipped(string title, int skip, int stay) =>
            $"The chat voted to skip \"{VoteFormat.Shorten(title)}\" (!skip {skip}, !stay {stay})!";

        /// <summary>The video stays: the chat wants it to, it is a tie, or <c>!skip</c> won without enough votes.</summary>
        /// <param name="cooldown">How long <c>!voteskip</c> is blocked now.</param>
        public static string Stays(string title, int skip, int stay, int required, TimeSpan cooldown)
        {
            var again = $"!voteskip can be used again in {VoteFormat.Wait(cooldown)}.";
            if (skip == stay)
                return $"It's a tie – \"{VoteFormat.Shorten(title)}\" keeps playing. {again}";

            return skip > stay
                ? $"!skip won {skip}:{stay}, but it needed {Votes(required)} – \"{VoteFormat.Shorten(title)}\" stays. {again}"
                : $"The chat voted to stay (!stay {stay}, !skip {skip}) – \"{VoteFormat.Shorten(title)}\" keeps playing. {again}";
        }

        private static string Standing(int skip, int stay) =>
            skip == stay ? "It's a tie so far" : $"{(skip > stay ? "!skip" : "!stay")} is in the lead";

        private static string Needed(int required) => $"Skipping needs a majority and at least {Votes(required)}.";

        /// <summary>"1 !skip vote", "3 !skip votes".</summary>
        public static string Votes(int count) => VoteFormat.Count(count, "!skip vote");
    }
}

using System;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>How the votes write titles, durations and counts, in the chat and on the vote ticker.</summary>
    public static class VoteFormat
    {
        /// <summary>Longer titles are cut off (<see cref="Shorten"/>), so a vote's messages stay readable.</summary>
        public const int MaxTitleLength = 70;

        /// <summary>The title, cut off with an ellipsis after <see cref="MaxTitleLength"/> characters.</summary>
        public static string Shorten(string title) =>
            title.Length <= MaxTitleLength ? title : title[..(MaxTitleLength - 1)].TrimEnd() + "…";

        /// <summary>"30 seconds", "1 minute", "90 seconds", "5 minutes": whole minutes as minutes, anything else as seconds.</summary>
        public static string Duration(TimeSpan duration)
        {
            if (duration.TotalSeconds >= 60 && duration.Seconds == 0)
                return duration.TotalMinutes == 1 ? "1 minute" : $"{(int)duration.TotalMinutes} minutes";

            return $"{(int)Math.Round(duration.TotalSeconds)} seconds";
        }

        /// <summary>"1:05" (minutes and seconds, rounded up); never negative.</summary>
        public static string TimeLeft(TimeSpan left)
        {
            var seconds = (int)Math.Ceiling(Math.Max(0, left.TotalSeconds));
            return $"{seconds / 60}:{seconds % 60:00}";
        }

        /// <summary>"30 minutes", "1 minute", "45 seconds": whole minutes rounded up, seconds below one minute.</summary>
        public static string Wait(TimeSpan wait)
        {
            if (wait < TimeSpan.FromMinutes(1))
                return $"{(int)Math.Ceiling(wait.TotalSeconds)} seconds";

            var minutes = (int)Math.Ceiling(wait.TotalMinutes);
            return minutes == 1 ? "1 minute" : $"{minutes} minutes";
        }

        /// <summary>"1 vote", "3 votes": <paramref name="noun"/> in the singular; the plural adds an "s".</summary>
        public static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
    }
}

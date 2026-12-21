using System;
using YouTubeVideoPlayer.Playlists;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>What the automatic swap's controls show and how their days and hours map to an interval; no window needed.</summary>
    public static class AutoSwapText
    {
        /// <summary>The line below the switch: when and to which playlist the next swap goes, and whether that is a problem.</summary>
        public static (string Text, bool IsWarning) Describe(IPlaylistRotation rotation)
        {
            if (!rotation.CanAutoSwap)
                return ("Add a second playlist to swap playlists automatically.", false);

            if (!rotation.AutoSwapEnabled)
                return ("Off: the playlist only changes when you switch it.", false);

            // A random pick is only made at the swap; until then the line can only say that it will be one.
            var candidates = rotation.GetSwapCandidates();
            if (candidates.Count == 0)
                return ("No other playlist can be played right now, so the playlist is not swapped.", true);

            var next = rotation.RandomSwapOrder && candidates.Count > 1 ? "a random playlist" : $"\"{candidates[0].Title}\"";
            var since = rotation.LastSwapUtc is { } last ? $" (counted from the last change, {last.LocalDateTime:g})" : string.Empty;
            if (rotation.IsSwapDue)
                return ($"Swap due: {next} follows the current video{since}.", false);

            var due = rotation.NextSwapUtc!.Value.LocalDateTime;
            return ($"Next: {next} on {due:g}, after the video that is playing then{since}.", false);
        }

        /// <summary>The interval of the number boxes; <c>null</c> for 0 days 0 hours, which is no interval (an hour is the shortest).</summary>
        public static TimeSpan? Interval(decimal days, decimal hours) =>
            days == 0 && hours == 0 ? null : TimeSpan.FromDays((double)days) + TimeSpan.FromHours((double)hours);

        /// <summary>The interval as the number boxes show it: whole days and the hours left over.</summary>
        public static (decimal Days, decimal Hours) Split(TimeSpan interval) => ((int)interval.TotalDays, interval.Hours);
    }
}

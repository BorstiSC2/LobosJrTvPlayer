using System;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Playback
{
    /// <summary>
    /// Log lines about the player: why a video was left (with VLC's own recent warnings and errors, which usually say
    /// what broke), and positions as they appear in them.
    /// </summary>
    internal static class PlayerProblemLog
    {
        /// <summary>Logs <paramref name="message"/> with the player's own recent warnings and errors.</summary>
        public static void Log(ILog log, IMediaPlayer player, string message)
        {
            var recent = player.RecentLog();
            log.Log(recent.Length == 0
                ? message + Environment.NewLine + "The player logged no warnings or errors."
                : message + Environment.NewLine + "The player's recent warnings and errors:" + Environment.NewLine
                    + string.Join(Environment.NewLine, recent));
        }

        /// <summary>A position for a log line; a negative one (the player does not know it) is "an unknown position".</summary>
        public static string FormatTime(long milliseconds)
        {
            if (milliseconds < 0)
                return "an unknown position";

            return PositionText.Format(TimeSpan.FromMilliseconds(milliseconds));
        }
    }
}

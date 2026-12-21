using System;
using System.Linq;
using System.Windows.Forms;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.YouTube;
using YouTubeVideoPlayer.YouTube.YtDlp;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// Prototype: <c>YouTubeVideoPlayer.exe --youtube-signin</c> opens only the YouTube sign-in window (no player, no
    /// Twitch bot), and leaves the log of a player that may be running as it is.
    /// </summary>
    public static class YouTubeSignInMode
    {
        public const string Argument = "--youtube-signin";

        /// <summary>Whether the command line asks for this mode.</summary>
        public static bool IsRequested(string[] args) => args.Any(a => a.Equals(Argument, StringComparison.OrdinalIgnoreCase));

        /// <summary>Shows the sign-in window until it is closed.</summary>
        public static void Run(ILog log)
        {
            var settings = AppSettings.Load(log);
            var ytDlpPath = YtDlpLocator.Find(settings.YouTube.YtDlp.Path, AppDomain.CurrentDomain.BaseDirectory);
            log.Log($"YouTube sign-in window opened ({Argument}).");
            Application.Run(new YouTubeSignInDialog(log, TestLookup(log, ytDlpPath)));
        }

        /// <summary>
        /// What "Test with yt-dlp" looks a video up with: yt-dlp at <paramref name="ytDlpPath"/> with the cookies file it is
        /// given; <c>null</c> without yt-dlp.
        /// </summary>
        public static Func<string, IYouTubeService>? TestLookup(ILog log, string? ytDlpPath) =>
            ytDlpPath == null ? null : cookiesFile => new YtDlpService(log, new YtDlpProcess(ytDlpPath), cookiesFile: cookiesFile);
    }
}

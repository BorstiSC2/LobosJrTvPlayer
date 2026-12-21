using System;
using System.Collections.Generic;
using System.Linq;

namespace YouTubeVideoPlayer.YouTube
{
    /// <summary>What looks up videos, streams and playlists on YouTube (<c>youtube.backend</c> in <c>appsettings.json</c>).</summary>
    public enum YouTubeBackend
    {
        /// <summary>The YoutubeExplode library, inside the app (the default).</summary>
        YoutubeExplode,

        /// <summary>yt-dlp.exe, run as a separate process for every lookup.</summary>
        YtDlp
    }

    /// <summary>
    /// The names of the backends, as a table: a new backend is a new row (and a value of <see cref="YouTubeBackend"/>), not
    /// another case in each method.
    /// </summary>
    public static class YouTubeBackendNames
    {
        /// <param name="DisplayName">The name used in the log and in messages.</param>
        /// <param name="SettingValue">The value written to <c>appsettings.json</c>.</param>
        private sealed record Names(string DisplayName, string SettingValue);

        private static readonly IReadOnlyDictionary<YouTubeBackend, Names> Table = new Dictionary<YouTubeBackend, Names>
        {
            [YouTubeBackend.YoutubeExplode] = new("YoutubeExplode", "youtubeExplode"),
            [YouTubeBackend.YtDlp] = new("yt-dlp", "ytDlp")
        };

        /// <summary>The name used in the log and in messages.</summary>
        public static string DisplayName(this YouTubeBackend backend) => Table[backend].DisplayName;

        /// <summary>The value written to <c>appsettings.json</c>.</summary>
        public static string SettingValue(this YouTubeBackend backend) => Table[backend].SettingValue;

        /// <summary>
        /// The backend a setting names: <c>youtubeExplode</c> or <c>ytDlp</c>, in any case, also written <c>yt-dlp</c> or
        /// <c>youtube_explode</c>. <c>null</c> for anything else.
        /// </summary>
        public static YouTubeBackend? Parse(string? value)
        {
            var key = Simplify(value ?? string.Empty);
            return Table.Where(row => Simplify(row.Value.SettingValue).Equals(key, StringComparison.OrdinalIgnoreCase))
                .Select(row => (YouTubeBackend?)row.Key)
                .FirstOrDefault();
        }

        private static string Simplify(string value) =>
            value.Replace("-", string.Empty).Replace("_", string.Empty).Replace(" ", string.Empty);
    }
}

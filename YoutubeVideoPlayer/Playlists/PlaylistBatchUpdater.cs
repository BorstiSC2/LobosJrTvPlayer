using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>The outcome of updating several playlists: what changed, and which failed (title and reason).</summary>
    public sealed record PlaylistBatchUpdateResult(IReadOnlyList<PlaylistUpdateResult> Updated, IReadOnlyList<string> Failures)
    {
        /// <summary>"Updated 3 playlist(s): +5 / −2 videos."</summary>
        public string Summary =>
            $"Updated {Updated.Count} playlist(s): +{Updated.Sum(r => r.Added)} / −{Updated.Sum(r => r.Removed)} videos.";
    }

    /// <summary>
    /// Updates several playlists one after another ("Update all", or several selected rows). A failure is logged and noted,
    /// and the others are still updated; a playlist removed meanwhile is skipped.
    /// </summary>
    public static class PlaylistBatchUpdater
    {
        /// <param name="starting">Called before each update with its position (1-based) and the playlist.</param>
        /// <param name="finished">Called after each update, whether it worked or not.</param>
        public static async Task<PlaylistBatchUpdateResult> UpdateAsync(
            ILog log,
            IPlaylistLibrary library,
            IReadOnlyList<PlaylistInfo> playlists,
            Action<int, PlaylistInfo>? starting = null,
            Action<PlaylistInfo>? finished = null)
        {
            var results = new List<PlaylistUpdateResult>();
            var failures = new List<string>();

            for (var i = 0; i < playlists.Count; i++)
            {
                var playlist = playlists[i];
                if (!library.Contains(playlist.Key))
                    continue;

                starting?.Invoke(i + 1, playlist);
                try
                {
                    results.Add(await library.UpdateAsync(playlist.Key));
                }
                catch (Exception ex)
                {
                    log.Log($"Updating playlist '{playlist.Title}' failed.", ex);
                    failures.Add($"{playlist.Title}: {ex.Message}");
                }

                finished?.Invoke(playlist);
            }

            return new PlaylistBatchUpdateResult(results, failures);
        }
    }
}

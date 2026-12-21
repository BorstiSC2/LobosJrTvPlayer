using System;
using System.Collections.Generic;

namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>
    /// Which playlist comes next, for the automatic swap and <c>!skipplaylist</c>. Pure logic over the list of playlists.
    /// </summary>
    internal static class SwapPlanner
    {
        /// <summary>
        /// The playlists a swap can go to, in list order from the one after the selected playlist (after "All playlists",
        /// <paramref name="selectedKey"/> <c>null</c>, from the first one): every other playlist except those that could
        /// not be loaded and those without videos. "All playlists" is never one of them.
        /// </summary>
        public static IReadOnlyList<PlaylistInfo> GetSwapCandidates(IReadOnlyList<PlaylistInfo> playlists, string? selectedKey)
        {
            var candidates = new List<PlaylistInfo>();
            var start = selectedKey == null ? -1 : IndexOf(playlists, selectedKey);
            for (var step = 1; step <= playlists.Count; step++)
            {
                var playlist = playlists[(start + step + playlists.Count) % playlists.Count];
                if (playlist.Key != selectedKey && IsPlayable(playlist))
                    candidates.Add(playlist);
            }

            return candidates;
        }

        /// <summary>
        /// The playlist that comes next: the first of <see cref="GetSwapCandidates"/> (the next one in the list), or with
        /// <paramref name="randomOrder"/> a random one of them. <c>null</c> if no other playlist can be played.
        /// </summary>
        public static PlaylistInfo? GetNextPlaylist(
            IReadOnlyList<PlaylistInfo> playlists, string? selectedKey, bool randomOrder, Random random)
        {
            var candidates = GetSwapCandidates(playlists, selectedKey);
            if (candidates.Count == 0)
                return null;

            return randomOrder ? candidates[random.Next(candidates.Count)] : candidates[0];
        }

        /// <summary>Loaded with videos, or still to be loaded (a failed playlist and an empty one are not).</summary>
        public static bool IsPlayable(PlaylistInfo playlist) => playlist.HasValidId && playlist.State switch
        {
            PlaylistLoadState.Loaded => playlist.VideoIds.Count > 0,
            PlaylistLoadState.Failed => false,
            _ => true
        };

        private static int IndexOf(IReadOnlyList<PlaylistInfo> playlists, string key)
        {
            for (var i = 0; i < playlists.Count; i++)
            {
                if (playlists[i].Key == key)
                    return i;
            }

            return -1;
        }
    }
}

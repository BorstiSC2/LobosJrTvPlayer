using System;
using System.Collections.Generic;

namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>
    /// Remembers where an ordered playlist is (<see cref="PlaylistEntry.LastVideoId"/> and the values next to it), so it
    /// continues there the next time it plays: after another playlist or after a restart.
    /// </summary>
    /// <remarks>
    /// Progress is saved with every video, but only as a convenience: if <c>playlists.json</c> cannot be written now (the
    /// save callback logs that and throws), it stays in memory and goes out with the next save.
    /// </remarks>
    internal sealed class PlaylistProgressTracker
    {
        private readonly Func<PlaylistInfo?> _selectedPlaylist;
        private readonly Func<string, PlaylistInfo?> _find;
        private readonly Action _save;

        // The playlist and the video that started last, as long as it belongs to the selected playlist. After an
        // automatic swap it still names the previous playlist, whose last video plays to its end.
        private string? _playingKey;
        private string? _playingVideoId;

        /// <param name="selectedPlaylist">The selected playlist, or <c>null</c> while all playlists are combined.</param>
        /// <param name="find">A playlist of the list by its key, or <c>null</c> if it was removed.</param>
        /// <param name="save">Saves the library; throws if that fails.</param>
        public PlaylistProgressTracker(Func<PlaylistInfo?> selectedPlaylist, Func<string, PlaylistInfo?> find, Action save)
        {
            _selectedPlaylist = selectedPlaylist;
            _find = find;
            _save = save;
        }

        /// <summary>
        /// Where the selected playlist (in order) continues when the video before is not one of its own: after the video
        /// that last played to its end, or at the one that was cut off, again from its start. The first video if
        /// nothing of it has played yet.
        /// </summary>
        public int ResumeIndex(IReadOnlyList<string> pool)
        {
            var entry = _selectedPlaylist()?.Entry;
            if (entry?.LastVideoId is not { } last || pool.Count == 0)
                return 0;

            var index = NextVideoPicker.IndexOf(pool, last);
            if (index < 0)
            {
                // An update removed the video: what took its place comes next.
                return entry.LastVideoIndex >= 0 && entry.LastVideoIndex < pool.Count ? entry.LastVideoIndex : 0;
            }

            return entry.LastVideoFinished ? (index + 1) % pool.Count : index;
        }

        /// <summary>
        /// A video started playing. If it is one of the selected playlist and that plays in order, the playlist continues
        /// there the next time it plays: with this video again if it is cut off, with the next one once it has played to
        /// its end (<see cref="RecordVideoFinished"/>).
        /// </summary>
        public void RecordVideoStarted(string videoId)
        {
            var playlist = _selectedPlaylist();
            var index = playlist == null ? -1 : NextVideoPicker.IndexOf(playlist.VideoIds, videoId);
            if (playlist == null || index < 0)
            {
                _playingKey = null;
                _playingVideoId = null;
                return;
            }

            _playingKey = playlist.Key;
            _playingVideoId = videoId;
            if (playlist.Shuffle)
                return;

            var entry = playlist.Entry;
            entry.LastVideoId = videoId;
            entry.LastVideoIndex = index;
            entry.LastVideoFinished = false;
            TrySave();
        }

        /// <summary>The video played to its end (not skipped or cut off), so its playlist continues with the next one.</summary>
        public void RecordVideoFinished(string videoId)
        {
            if (_playingVideoId != videoId || _playingKey == null || _find(_playingKey) is not { } playlist)
                return;

            var entry = playlist.Entry;
            if (entry.LastVideoId != videoId || entry.LastVideoFinished)
                return;

            entry.LastVideoFinished = true;
            TrySave();
        }

        private void TrySave()
        {
            try
            {
                _save();
            }
            catch
            {
                // Logged by the save callback; the progress is written with the next save.
            }
        }
    }
}

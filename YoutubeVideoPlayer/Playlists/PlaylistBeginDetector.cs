using System;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>
    /// Says when another playlist has begun: after a change of the selection (an automatic swap, <c>!skipplaylist</c> or the
    /// playlist dialog), at the first video that starts from the new pool. After an automatic swap the current video still
    /// plays to its end, and a vote winner from the old playlist may play before the new one begins: those do not count.
    /// A later change replaces one that has not begun yet. Used by the chat announcement and the audio cues.
    /// </summary>
    /// <remarks>Must be used on the UI thread.</remarks>
    public sealed class PlaylistBeginDetector : IDisposable
    {
        /// <summary>The name of the selection that combines every playlist.</summary>
        public const string AllPlaylistsName = "All playlists";

        private readonly IPlaylistPool _playlists;
        private readonly INowPlayingInfo _playback;
        private string? _pendingTitle;

        public PlaylistBeginDetector(IPlaylistPool playlists, INowPlayingInfo playback)
        {
            _playlists = playlists;
            _playback = playback;

            _playlists.PoolChanged += OnPoolChanged;
            _playback.NowPlayingChanged += OnNowPlayingChanged;
        }

        /// <summary>The first video of a newly selected playlist started; the argument is the playlist's title.</summary>
        public event EventHandler<string>? Began;

        private void OnPoolChanged(object? sender, PoolChangedEventArgs e)
        {
            if (e.SelectionChanged)
                _pendingTitle = _playlists.PlaylistTitle ?? AllPlaylistsName;
        }

        private void OnNowPlayingChanged(object? sender, NowPlaying video)
        {
            if (_pendingTitle is not { } title || !_playlists.IsInPool(video.VideoId))
                return;

            _pendingTitle = null;
            Began?.Invoke(this, title);
        }

        public void Dispose()
        {
            _playlists.PoolChanged -= OnPoolChanged;
            _playback.NowPlayingChanged -= OnNowPlayingChanged;
        }
    }
}

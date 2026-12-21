using System;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Twitch;

namespace YouTubeVideoPlayer
{
    /// <summary>
    /// Connects the managers: runs the startup sequence and starts or switches playback
    /// whenever the set of playable videos changes.
    /// </summary>
    /// <summary>The start of the app as the window sees it (implemented by <see cref="AppCoordinator"/>).</summary>
    public interface IAppStartup
    {
        /// <summary>There is nothing to play and no playlist is loading anymore.</summary>
        event EventHandler? NoVideosAvailable;

        /// <summary>Starts the bot and loads the playlists; playback starts once there are videos.</summary>
        Task StartAsync();
    }

    public sealed class AppCoordinator : IAppStartup, IDisposable
    {
        private readonly ILog _log;
        private readonly IPlaybackLifecycle _playback;
        private readonly IPlaylistPool _playlists;
        private readonly IPlaybackProgress _progress;
        private readonly ITwitchConnection? _twitch;
        private bool _initialized;
        private bool _playbackStarted;
        private bool _standbyDone;
        private bool _noVideosReported;

        /// <param name="progress">Told which videos start and finish, so an ordered playlist continues where it was.</param>
        public AppCoordinator(ILog log, IPlaybackLifecycle playback, IPlaylistPool playlists, IPlaybackProgress progress, ITwitchConnection? twitch)
        {
            _log = log;
            _playback = playback;
            _playlists = playlists;
            _progress = progress;
            _twitch = twitch;

            _playlists.PoolChanged += OnPoolChanged;
            _playlists.PlaylistsChanged += OnPlaylistsChanged;
            _playback.NoVideosAvailable += OnPlaybackRanOutOfVideos;

            // An ordered playlist remembers where it is, so it continues there when it plays again.
            _playback.NowPlayingChanged += OnVideoStarted;
            _playback.VideoFinished += OnVideoFinished;
        }

        private void OnVideoStarted(object? sender, NowPlaying video) => _progress.RecordVideoStarted(video.VideoId);

        private void OnVideoFinished(object? sender, NowPlaying video) => _progress.RecordVideoFinished(video.VideoId);

        /// <summary>There is nothing to play and no playlist is loading anymore.</summary>
        public event EventHandler? NoVideosAvailable;

        public async Task StartAsync()
        {
            _twitch?.StartAsync().FireAndForget(_log, "Starting the Twitch bot failed.");

            try
            {
                await _playlists.InitializeAsync();
            }
            catch (Exception ex)
            {
                _log.Log("Loading the playlists failed.", ex);
            }

            _initialized = true;
            StartPlaybackIfPossible();
        }

        private void OnPoolChanged(object? sender, PoolChangedEventArgs e)
        {
            if (!_initialized)
                return;

            if (!_playbackStarted)
                StartPlaybackIfPossible();
            else if (e.SelectionChanged && !e.KeepCurrentVideo)
            {
                // A video queued by a chat vote comes from the previous selection.
                _playback.ClearQueuedVideo();
                _log.Log("The playlist selection changed; skipping to a video of the new selection.");
                _playback.SkipAsync().FireAndForget(_log, "Switching to the selected playlist failed.");
            }
            // Otherwise the pool only grew or was updated, or an automatic swap lets the current video play to its end
            // (it only swaps while no vote winner is queued); the next video comes from the new pool.
        }

        private void OnPlaylistsChanged(object? sender, EventArgs e)
        {
            // Covers the case that the last background load finished without any playable video.
            if (_initialized && !_playbackStarted)
                StartPlaybackIfPossible();
        }

        private void OnPlaybackRanOutOfVideos(object? sender, EventArgs e)
        {
            _playbackStarted = false;
            StartPlaybackIfPossible();
        }

        private void StartPlaybackIfPossible()
        {
            if (_playlists.PoolCount > 0)
            {
                _playbackStarted = true;
                _noVideosReported = false;

                // The app opens paused: the first video is prepared and starts when the user presses Play.
                // Later starts (e.g. after the pool ran empty) play at once.
                if (!_standbyDone)
                {
                    _standbyDone = true;
                    _playback.EnterStandby();
                }
                else
                {
                    _log.Log("Videos are available again; starting playback.");
                    _playback.PlayNextAsync().FireAndForget(_log, "Starting playback failed.");
                }
            }
            else if (!_playlists.IsLoading && !_noVideosReported)
            {
                _noVideosReported = true;
                NoVideosAvailable?.Invoke(this, EventArgs.Empty);
            }
        }

        public void Dispose()
        {
            _playlists.PoolChanged -= OnPoolChanged;
            _playlists.PlaylistsChanged -= OnPlaylistsChanged;
            _playback.NoVideosAvailable -= OnPlaybackRanOutOfVideos;
            _playback.NowPlayingChanged -= OnVideoStarted;
            _playback.VideoFinished -= OnVideoFinished;
        }
    }
}

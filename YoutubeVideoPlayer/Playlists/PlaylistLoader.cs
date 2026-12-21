using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.YouTube;

namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>
    /// Fills a playlist with its video IDs: from its cache file, or downloaded from YouTube if there is none (or when the
    /// playlist is downloaded again), and writes the download to the cache.
    /// </summary>
    /// <remarks>
    /// Must be called on the UI thread. Cache reads, downloads and cache writes run on the thread pool; the result is
    /// applied to the <see cref="PlaylistInfo"/> after the <c>await</c>, back on the UI thread, in one step. Concurrent
    /// loads of the same playlist share one load.
    /// </remarks>
    internal sealed class PlaylistLoader
    {
        private readonly ILog _log;
        private readonly IYouTubeService _youtube;
        private readonly IPlaylistCache _cache;
        private readonly TimeProvider _time;
        private readonly Action _playlistsChanged;
        private readonly Func<PlaylistInfo, bool> _isListed;
        private readonly Dictionary<string, Task> _loadTasks = new(StringComparer.Ordinal);

        /// <param name="time">The clock for <see cref="PlaylistCacheData.FetchedAtUtc"/>.</param>
        /// <param name="playlistsChanged">Called whenever the load state of a playlist changes.</param>
        /// <param name="isListed">Whether a playlist is still in the list (it may be removed while it downloads).</param>
        public PlaylistLoader(
            ILog log,
            IYouTubeService youtube, IPlaylistCache cache, TimeProvider time, Action playlistsChanged, Func<PlaylistInfo, bool> isListed)
        {
            _log = log;
            _youtube = youtube;
            _cache = cache;
            _time = time;
            _playlistsChanged = playlistsChanged;
            _isListed = isListed;
        }

        /// <summary>Like <see cref="EnsureLoadedAsync"/>, but a failure is only logged; returns whether the playlist loaded.</summary>
        public async Task<bool> TryEnsureLoadedAsync(PlaylistInfo playlist)
        {
            try
            {
                await EnsureLoadedAsync(playlist);
                return true;
            }
            catch (Exception ex)
            {
                _log.Log($"Loading playlist '{playlist.Title}' failed.", ex);
                return false;
            }
        }

        /// <summary>Loads the playlist from cache or YouTube, reusing a load that is already running.</summary>
        public Task EnsureLoadedAsync(PlaylistInfo playlist)
        {
            if (playlist.State == PlaylistLoadState.Loaded)
                return Task.CompletedTask;

            if (_loadTasks.TryGetValue(playlist.Key, out var running))
                return running;

            return StartTrackedLoad(playlist, forceDownload: false);
        }

        /// <summary>The load of the playlist that is running now, or <c>null</c> if there is none.</summary>
        public Task? RunningLoad(string playlistKey) => _loadTasks.TryGetValue(playlistKey, out var running) ? running : null;

        /// <summary>
        /// Downloads the playlist from YouTube again, without reading its cache. If the download fails, the previous video
        /// IDs stay in use and the task fails. Wait for a <see cref="RunningLoad"/> first, so the playlist is not
        /// downloaded twice at once.
        /// </summary>
        public Task DownloadAgainAsync(PlaylistInfo playlist) => StartTrackedLoad(playlist, forceDownload: true);

        /// <summary>Starts a load and registers it in <see cref="_loadTasks"/> until it completes.</summary>
        private Task StartTrackedLoad(PlaylistInfo playlist, bool forceDownload)
        {
            var task = LoadCoreAsync(playlist, forceDownload);
            _loadTasks[playlist.Key] = task;
            _ = RemoveWhenDoneAsync(playlist.Key, task);
            return task;
        }

        private async Task RemoveWhenDoneAsync(string playlistKey, Task task)
        {
            try
            {
                await task;
            }
            catch
            {
                // Observed and handled by whoever awaits the load.
            }

            if (_loadTasks.TryGetValue(playlistKey, out var current) && current == task)
                _loadTasks.Remove(playlistKey);
        }

        private async Task LoadCoreAsync(PlaylistInfo playlist, bool forceDownload)
        {
            if (!playlist.HasValidId)
            {
                playlist.State = PlaylistLoadState.Failed;
                playlist.Error = "Not a valid YouTube playlist link.";
                _playlistsChanged();
                throw new InvalidOperationException($"'{playlist.Url}' is not a valid YouTube playlist link.");
            }

            var previousState = playlist.State;
            playlist.State = PlaylistLoadState.Loading;
            playlist.Error = null;
            _playlistsChanged();

            try
            {
                PlaylistCacheData? data = null;
                if (!forceDownload)
                    data = await Task.Run(() => _cache.TryRead(playlist.Key));

                if (data == null)
                {
                    _log.Log($"Downloading video IDs of playlist '{playlist.Title}' ({playlist.Key})...");
                    data = await Task.Run(() => DownloadAsync(playlist.Key, playlist.Title));

                    // YouTube sometimes answers with nothing at all (a consent or region page, a playlist that was made
                    // private). That must not replace a list that works: the update fails and the old list stays.
                    if (data.VideoIds.Count == 0 && playlist.VideoIds.Count > 0)
                    {
                        throw new InvalidOperationException(
                            $"YouTube returned no videos for \"{playlist.Title}\". Its {playlist.VideoIds.Count} known videos are kept.");
                    }

                    // The playlist may have been removed while it was downloading. A playlist without videos is not
                    // cached, so the next start asks YouTube again instead of remembering an empty answer.
                    if (data.VideoIds.Count > 0 && _isListed(playlist))
                        await TryWriteCacheAsync(data);

                    _log.Log($"Downloaded {data.VideoIds.Count} video IDs of playlist '{playlist.Title}'.");
                }

                playlist.VideoIds = data.VideoIds;
                playlist.FetchedAtUtc = data.FetchedAtUtc;
                playlist.State = PlaylistLoadState.Loaded;
            }
            catch (Exception ex)
            {
                playlist.Error = ex.Message;

                // A failed update keeps the previously loaded video IDs usable.
                playlist.State = previousState == PlaylistLoadState.Loaded && playlist.VideoIds.Count > 0
                    ? PlaylistLoadState.Loaded
                    : PlaylistLoadState.Failed;
                throw;
            }
            finally
            {
                _playlistsChanged();
            }
        }

        /// <summary>The cache only saves a download the next time; failing to write it must not lose the download.</summary>
        private async Task TryWriteCacheAsync(PlaylistCacheData data)
        {
            try
            {
                await Task.Run(() => _cache.Write(data));
            }
            catch (Exception ex)
            {
                _log.Log($"Could not cache the video IDs of playlist '{data.Title}'. They are downloaded again next time.", ex);
            }
        }

        private async Task<PlaylistCacheData> DownloadAsync(string playlistId, string title)
        {
            var downloaded = await _youtube.GetPlaylistVideoIdsAsync(playlistId, CancellationToken.None);

            // Keep the playlist order, but drop videos that appear more than once.
            var ids = downloaded.Distinct(StringComparer.Ordinal).ToList();

            return new PlaylistCacheData
            {
                PlaylistId = playlistId,
                Title = title,
                FetchedAtUtc = _time.GetUtcNow().UtcDateTime,
                VideoIds = ids
            };
        }
    }
}

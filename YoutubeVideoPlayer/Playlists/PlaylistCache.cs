using System;
using System.IO;
using System.Linq;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>The video IDs of each playlist, kept between runs (implemented by <see cref="PlaylistCache"/>).</summary>
    public interface IPlaylistCache
    {
        /// <summary>The cached data, or <c>null</c> if there is no usable cache.</summary>
        PlaylistCacheData? TryRead(string playlistId);

        bool Exists(string playlistId);

        void Write(PlaylistCacheData data);

        /// <summary>Deletes the cache of a playlist; a failure is only logged.</summary>
        void Delete(string playlistId);
    }

    /// <summary>
    /// Stores the video IDs of each playlist in its own file (<c>PlaylistCache/&lt;playlistId&gt;.json</c>),
    /// so playlists only have to be downloaded from YouTube once or when the user asks for an update.
    /// Methods are thread-safe as long as each playlist is written by one caller at a time.
    /// </summary>
    public sealed class PlaylistCache : IPlaylistCache
    {
        private readonly ILog _log;
        private readonly string _directory;

        public PlaylistCache(ILog log, string? baseDirectory = null)
        {
            _log = log;
            _directory = Path.Combine(baseDirectory ?? AppDomain.CurrentDomain.BaseDirectory, "PlaylistCache");
        }

        /// <summary>Returns the cached data, or <c>null</c> if there is no usable cache file.</summary>
        public PlaylistCacheData? TryRead(string playlistId)
        {
            var path = GetPath(playlistId);
            try
            {
                var data = JsonFile.ReadOrQuarantine<PlaylistCacheData>(_log, path, "it will be downloaded again.");
                if (data == null)
                    return null;

                data.VideoIds ??= new();
                return data;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not readable right now (locked, no access) is no sign of a damaged file: leave it alone and download.
                _log.Log($"Could not read the cache of playlist '{playlistId}'. It will be downloaded again.", ex);
                return null;
            }
        }

        public bool Exists(string playlistId) => File.Exists(GetPath(playlistId));

        public void Write(PlaylistCacheData data) => JsonFile.WriteAtomic(GetPath(data.PlaylistId), data);

        public void Delete(string playlistId)
        {
            try
            {
                var path = GetPath(playlistId);
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                _log.Log($"Could not delete the cache of playlist '{playlistId}'.", ex);
            }
        }

        private string GetPath(string playlistId)
        {
            // YouTube playlist IDs only contain [A-Za-z0-9_-]; strip anything else to be safe.
            var safeName = new string(playlistId.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
            return Path.Combine(_directory, safeName + ".json");
        }
    }
}

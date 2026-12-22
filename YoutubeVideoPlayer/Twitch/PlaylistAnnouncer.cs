using System;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;

namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// Tells the chat when another playlist has begun: after a change of the playlist (an automatic swap,
    /// <c>!skipplaylist</c> or a switch in the playlist dialog) it posts <see cref="MessageFormat"/> as soon as the
    /// first video of the new playlist starts (<see cref="PlaylistBeginDetector"/>). Nothing is posted while the bot is
    /// not connected.
    /// </summary>
    /// <remarks>Must be used on the UI thread.</remarks>
    public sealed class PlaylistAnnouncer : IDisposable
    {
        internal const string MessageFormat = "New Playlist has begun: {0}";

        /// <summary>The name of the selection that combines every playlist.</summary>
        internal const string AllPlaylistsName = PlaylistBeginDetector.AllPlaylistsName;

        private readonly ILog _log;
        private readonly IChatChannel _chat;
        private readonly PlaylistBeginDetector _detector;

        public PlaylistAnnouncer(ILog log, IChatChannel chat, IPlaylistPool playlists, INowPlayingInfo playback)
        {
            _log = log;
            _chat = chat;
            _detector = new PlaylistBeginDetector(playlists, playback);
            _detector.Began += OnBegan;
        }

        private void OnBegan(object? sender, string title)
        {
            if (!_chat.IsConnected)
                return;

            SendAsync(string.Format(MessageFormat, title)).FireAndForget(_log, "Announcing the new playlist failed.");
        }

        private async Task SendAsync(string message)
        {
            _log.Log($"Announcing in chat: {message}");
            await _chat.SendMessageAsync(message);
        }

        public void Dispose()
        {
            _detector.Began -= OnBegan;
            _detector.Dispose();
        }
    }
}

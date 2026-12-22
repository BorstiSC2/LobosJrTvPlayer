using System;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;

namespace YouTubeVideoPlayer.Twitch.Commands
{
    /// <summary>
    /// <c>!playlist</c> (everybody, it only reads): the name of the playlist the current video is from and whether it plays
    /// shuffled (random order) or in playlist order.
    /// </summary>
    /// <remarks>
    /// Also while all playlists are combined, and after an automatic swap, when the last video of the previous playlist
    /// still plays. Only without a video, or with one that is in no playlist anymore, it names the selection instead.
    /// </remarks>
    public sealed class PlaylistCommand : IChatCommand
    {
        private readonly INowPlayingInfo _playback;
        private readonly IVideoOrigin _origin;
        private readonly IShuffleControl _selection;

        public PlaylistCommand(INowPlayingInfo playback, IVideoOrigin origin, IShuffleControl selection, TimeSpan cooldown)
        {
            _playback = playback;
            _origin = origin;
            _selection = selection;
            Cooldown = cooldown;
        }

        public string Name => "playlist";

        public string Description =>
            "Tells you which playlist the current video is from and whether it plays in random order.";

        public bool RequiresModerator => false;

        public TimeSpan Cooldown { get; }

        public Task<string?> ExecuteAsync(ChatCommandContext context)
        {
            var reply = _playback.Current is { } video && _origin.FindOrigin(video.VideoId) is { } origin
                ? Describe(Quote(origin.PlaylistTitle), origin.IsShuffled)
                : Describe(
                    _selection.CanChangeShuffle ? Quote(_selection.PlaylistTitle) : "all playlists combined",
                    _selection.IsShuffled);

            return Task.FromResult<string?>(reply);
        }

        private static string Quote(string? title) => string.IsNullOrWhiteSpace(title) ? "(no name)" : $"\"{title}\"";

        private static string Describe(string name, bool shuffled) =>
            $"Current playlist: {name} ({(shuffled ? "shuffled" : "in playlist order")}).";
    }

    /// <summary>
    /// <c>!skipplaylist</c> (moderators, broadcaster and privileged users): switches to the next playlist now, like the
    /// automatic swap but without waiting for the end of the current video. The bot announces the new playlist when
    /// its first video starts (<see cref="PlaylistAnnouncer"/>), so a successful switch needs no reply of its own.
    /// </summary>
    public sealed class SkipPlaylistCommand : IChatCommand
    {
        internal const string NoOtherPlaylist = "There is no other playlist to switch to.";

        private readonly ILog _log;
        private readonly IPlaylistSwitch _switch;

        public SkipPlaylistCommand(ILog log, IPlaylistSwitch playlistSwitch, TimeSpan cooldown)
        {
            _log = log;
            _switch = playlistSwitch;
            Cooldown = cooldown;
        }

        public string Name => "skipplaylist";

        public string Description =>
            "Switches to the next playlist right away.";

        public bool RequiresModerator => true;

        public TimeSpan Cooldown { get; }

        /// <summary>Shares one cooldown with the other commands that change what plays.</summary>
        public string CooldownGroup => ChatCommandManager.PlaybackControlCooldownGroup;

        public async Task<string?> ExecuteAsync(ChatCommandContext context)
        {
            if (!_switch.HasOtherPlaylist)
                return NoOtherPlaylist;

            try
            {
                var title = await _switch.SwitchToNextPlaylistAsync();
                if (title == null)
                    return NoOtherPlaylist;

                _log.Log($"Switched to playlist \"{title}\" for {context.Username} (!skipplaylist).");
                return null;
            }
            catch (Exception ex)
            {
                _log.Log("Switching to the next playlist via chat failed.", ex);
                return "The playlist could not be changed.";
            }
        }
    }

    /// <summary>
    /// <c>!playlistshufflestatus</c> (everybody, it only reads): tells whether the next playlist (of the automatic swap
    /// and of <c>!skipplaylist</c>) is picked at random or the playlists take turns in the order of the list.
    /// </summary>
    public sealed class PlaylistShuffleStatusCommand : IChatCommand
    {
        private readonly IPlaylistSwitch _switch;

        public PlaylistShuffleStatusCommand(IPlaylistSwitch playlistSwitch, TimeSpan cooldown)
        {
            _switch = playlistSwitch;
            Cooldown = cooldown;
        }

        public string Name => "playlistshufflestatus";

        public string Description =>
            "Tells you whether the next playlist is picked at random or the playlists take turns in a fixed order.";

        public bool RequiresModerator => false;

        public TimeSpan Cooldown { get; }

        public Task<string?> ExecuteAsync(ChatCommandContext context) =>
            Task.FromResult<string?>(PlaylistShuffleTexts.Status(_switch.RandomOrder, changed: false));
    }

    /// <summary>
    /// <c>!toggleplaylistshuffle</c> (moderators, broadcaster and privileged users): switches between a random next
    /// playlist and the order of the list (like the switch in the playlist dialog), saves it and posts the new value.
    /// </summary>
    public sealed class TogglePlaylistShuffleCommand : IChatCommand
    {
        private readonly ILog _log;

        private readonly IPlaylistSwitch _switch;

        public TogglePlaylistShuffleCommand(ILog log, IPlaylistSwitch playlistSwitch, TimeSpan cooldown)
        {
            _log = log;
            _switch = playlistSwitch;
            Cooldown = cooldown;
        }

        public string Name => "toggleplaylistshuffle";

        public string Description =>
            "Switches between picking the next playlist at random and going through the playlists in a fixed order.";

        public bool RequiresModerator => true;

        public TimeSpan Cooldown { get; }

        public Task<string?> ExecuteAsync(ChatCommandContext context)
        {
            bool random;
            try
            {
                random = _switch.ToggleRandomOrder();
            }
            catch (Exception ex)
            {
                _log.Log("Toggling the playlist order via chat failed.", ex);
                return Task.FromResult<string?>("The playlist order could not be changed.");
            }

            return Task.FromResult<string?>(PlaylistShuffleTexts.Status(random, changed: true));
        }
    }

    /// <summary>The chat texts that describe how the next playlist is chosen.</summary>
    internal static class PlaylistShuffleTexts
    {
        public static string Status(bool random, bool changed)
        {
            var now = changed ? "now " : string.Empty;
            return random
                ? $"Playlist shuffle is {now}ON: the next playlist is picked at random."
                : $"Playlist shuffle is {now}OFF: the playlists take turns in the order of the list.";
        }
    }
}

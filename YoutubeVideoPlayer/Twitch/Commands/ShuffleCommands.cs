using System;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playlists;

namespace YouTubeVideoPlayer.Twitch.Commands
{
    /// <summary>
    /// <c>!shuffle</c>: tells whether the playing playlist is shuffled (random order) or plays in playlist order;
    /// <c>on</c> / <c>off</c> changes and saves it (see <see cref="SwitchCommand"/>).
    /// </summary>
    public sealed class ShuffleCommand : SwitchCommand
    {
        private readonly IShuffleControl _shuffle;

        public ShuffleCommand(ILog log, IShuffleControl shuffle, TimeSpan cooldown) : base(log, cooldown)
        {
            _shuffle = shuffle;
        }

        public override string Name => "shuffle";

        public override string Description =>
            "Tells you whether the current playlist plays in random order or in its normal order. Moderators can change it with !shuffle on or !shuffle off.";

        protected override bool IsOn => _shuffle.IsShuffled;

        protected override string? Obstacle => _shuffle.CanChangeShuffle
            ? null
            : "All playlists are mixed, so the videos always play in random order. Select a single playlist in the app to change that.";

        protected override string FailedReply => "The shuffle setting could not be changed.";

        protected override void Set(bool on) => _shuffle.SetShuffled(on);

        protected override string Describe(string now)
        {
            if (!_shuffle.CanChangeShuffle)
                return "All playlists are mixed, so the videos play in random order.";

            var playlist = string.IsNullOrWhiteSpace(_shuffle.PlaylistTitle) ? "the current playlist" : $"\"{_shuffle.PlaylistTitle}\"";
            return _shuffle.IsShuffled
                ? $"Shuffle is {now}ON for {playlist}: the videos play in random order."
                : $"Shuffle is {now}OFF for {playlist}: the videos play in playlist order.";
        }
    }

    /// <summary>
    /// <c>!playlistshuffle</c>: tells whether the next playlist (of the automatic swap and of <c>!skipplaylist</c>) is
    /// picked at random or the playlists take turns in the order of the list; <c>on</c> / <c>off</c> changes and saves it,
    /// like the switch in the playlist dialog (see <see cref="SwitchCommand"/>).
    /// </summary>
    public sealed class PlaylistShuffleCommand : SwitchCommand
    {
        private readonly IPlaylistSwitch _switch;

        public PlaylistShuffleCommand(ILog log, IPlaylistSwitch playlistSwitch, TimeSpan cooldown) : base(log, cooldown)
        {
            _switch = playlistSwitch;
        }

        public override string Name => "playlistshuffle";

        public override string Description =>
            "Tells you whether the next playlist is picked at random or the playlists take turns in a fixed order. Moderators can change it with !playlistshuffle on or !playlistshuffle off.";

        protected override bool IsOn => _switch.RandomOrder;

        protected override string FailedReply => "The playlist order could not be changed.";

        protected override void Set(bool on) => _switch.SetRandomOrder(on);

        protected override string Describe(string now) => _switch.RandomOrder
            ? $"Playlist shuffle is {now}ON: the next playlist is picked at random."
            : $"Playlist shuffle is {now}OFF: the playlists take turns in the order of the list.";
    }
}

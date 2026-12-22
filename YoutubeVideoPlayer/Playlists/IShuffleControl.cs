namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>
    /// The shuffle setting of the playlist that is playing (implemented by <see cref="PlaylistManager"/>);
    /// what the chat commands <c>!shuffle</c> and <c>!playlist</c> work with.
    /// </summary>
    public interface IShuffleControl : ISelectedPlaylist
    {
        /// <summary>
        /// <c>false</c> while all playlists are combined: that mix always plays in random order,
        /// because there is no single playlist order.
        /// </summary>
        bool CanChangeShuffle { get; }

        /// <summary>The videos play in random order (otherwise one after the other in playlist order).</summary>
        bool IsShuffled { get; }

        /// <summary>Changes the setting of the playing playlist and saves it.</summary>
        /// <exception cref="System.InvalidOperationException"><see cref="CanChangeShuffle"/> is <c>false</c>.</exception>
        void SetShuffled(bool shuffled);
    }
}

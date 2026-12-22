namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>
    /// Which playlist a video is from (implemented by <see cref="PlaylistManager"/>); what the chat command
    /// <c>!playlist</c> works with.
    /// </summary>
    public interface IVideoOrigin
    {
        /// <summary>
        /// The playlist a video is from, or <c>null</c> if none has it. If several do, the selected one counts, otherwise
        /// the first in the list.
        /// </summary>
        VideoOrigin? FindOrigin(string videoId);
    }

    /// <summary>The playlist a video is from.</summary>
    /// <param name="PlaylistTitle">The name of the playlist.</param>
    /// <param name="IsShuffled">
    /// Its videos play in random order: its own setting, or always while all playlists are combined.
    /// </param>
    public sealed record VideoOrigin(string PlaylistTitle, bool IsShuffled);
}

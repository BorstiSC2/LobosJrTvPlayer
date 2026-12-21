using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;

namespace YouTubeVideoPlayer.Playback
{
    /// <summary>The video that is currently loaded into the player.</summary>
    /// <param name="VideoId">The YouTube ID or URL the video was started from.</param>
    /// <param name="Title">The video title from YouTube.</param>
    /// <param name="Duration">The duration reported by YouTube; <c>null</c> for live streams or if unknown.</param>
    public sealed record NowPlaying(string VideoId, string Title, TimeSpan? Duration);

    /// <summary>What <see cref="IPlaybackControl.Reload"/> did.</summary>
    public enum ReloadResult
    {
        /// <summary>The reload runs.</summary>
        Started,

        /// <summary>No video plays (none yet, standing by, or the next one waits for a vote).</summary>
        NothingPlaying,

        /// <summary>A video is being loaded right now (a skip, a resume, or another reload).</summary>
        Busy
    }

    /// <summary>A hold on the change to the next video, see <see cref="IPlaybackControl.HoldNextVideo"/>.</summary>
    public interface IPlaybackHold
    {
        /// <summary>
        /// When the hold is expected to be released (on the player's clock), shown as a countdown while the player
        /// waits; <c>null</c> while it is not known yet.
        /// </summary>
        DateTimeOffset? Until { get; set; }

        /// <summary>Lets the player continue: if it is already waiting, the next video starts now. Later calls do nothing.</summary>
        void Release();
    }

    /// <summary>
    /// Supplies the IDs of the videos the player picks from, in the order of the playing playlist:
    /// random if it is shuffled, otherwise one after the other (starting over after the last one).
    /// </summary>
    public interface IVideoSource
    {
        /// <summary>
        /// Picks the video that follows <paramref name="currentVideoId"/>: a random one if the playlist is
        /// shuffled, otherwise the next one in playlist order. Without a current video (or one that is not in
        /// the playlist) an ordered playlist starts at its first video.
        /// </summary>
        bool TryGetNextVideoId(string? currentVideoId, [NotNullWhen(true)] out string? videoId);

        /// <summary>
        /// Returns up to <paramref name="count"/> different videos that could follow
        /// <paramref name="currentVideoId"/>, never including it: random ones if the playlist is shuffled,
        /// otherwise the next ones in playlist order.
        /// </summary>
        IReadOnlyList<string> GetNextVideoIds(int count, string? currentVideoId);

        /// <summary>
        /// Raised when the videos or their order changed (another playlist, an update, a different
        /// shuffle setting), so a choice that was made in advance is out of date.
        /// </summary>
        event EventHandler? SequenceChanged;
    }
}

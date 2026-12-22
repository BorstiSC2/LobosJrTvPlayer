using System;

namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>The streamer's main channel going live (implemented by <see cref="MainChannelWatcher"/>).</summary>
    public interface ILiveAlerts
    {
        /// <summary>
        /// The main channel went live: a new stream, not one that was live already at the first check or came back after a
        /// short break. Raised on the UI thread when it is seen, whether or not the chat can be told at that moment.
        /// </summary>
        event EventHandler? WentLive;
    }
}

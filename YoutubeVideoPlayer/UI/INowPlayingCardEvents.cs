using System;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>When the "now playing" card really comes up and goes away (implemented by <see cref="VideoPlayerForm"/>).</summary>
    public interface INowPlayingCardEvents
    {
        /// <summary><c>true</c> when the card starts to appear, <c>false</c> when it starts to go away. Raised on the UI thread.</summary>
        event EventHandler<bool>? NowPlayingCardShowingChanged;
    }
}

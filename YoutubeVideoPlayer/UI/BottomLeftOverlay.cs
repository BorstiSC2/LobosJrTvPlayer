using System.Collections.Generic;
using System.Linq;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// Decides what the bottom left of the video shows. Two overlays share that place and are never up at the same time:
    /// the strip (a status text, or the ticker of a running vote) and the "now playing" card. The window feeds this class
    /// what should be shown and what is visible, and applies its answers to the controls; the rules live here, without
    /// any window, so they can be tested on their own.
    /// </summary>
    /// <remarks>
    /// The strip only gets its content once the card is completely gone: a status text makes the card close at once, a
    /// vote waits until the card's time is up. The card only comes up once the strip is gone, never while a status text
    /// is set, and no vote brings it up.
    /// </remarks>
    public sealed class BottomLeftOverlay
    {
        /// <summary>The status text the strip should show ("Loading..."); empty for none.</summary>
        public string StatusText { get; private set; } = string.Empty;

        public AnimatedAvatar? StatusAvatar { get; private set; }

        /// <summary>The ticker of the running vote, once its options are known; <c>null</c> without one.</summary>
        public TickerContent? Ticker { get; private set; }

        /// <summary>
        /// A vote runs (also one that still looks up its options and is not shown yet): it has the card's place, and the
        /// card's schedule is blocked meanwhile.
        /// </summary>
        public bool VoteRunning { get; private set; }

        /// <summary>Sets the status text (blank clears it).</summary>
        public void SetStatus(string text, AnimatedAvatar? avatar)
        {
            StatusText = string.IsNullOrWhiteSpace(text) ? string.Empty : text;
            StatusAvatar = avatar;
        }

        /// <summary>
        /// Takes the votes' displays (the first that has a vote wins: only one runs at a time). A vote that is still looking
        /// up its options only shows once they are known; a ticker that is up (a won <c>!voteskip</c> that started this vote)
        /// stays until then, so the strip has no gap.
        /// </summary>
        public void SetVotes(IEnumerable<VoteDisplay?> displays)
        {
            var display = displays.FirstOrDefault(d => d != null);
            VoteRunning = display != null;
            if (display == null)
                Ticker = null;
            else if (VoteTicker.IsComplete(display))
                Ticker = VoteTicker.From(display);
        }

        /// <summary>
        /// Whether the strip may take its content now: not while the card is visible and the strip would show something
        /// (it waits until the card has disappeared; an empty strip may always be applied).
        /// </summary>
        public bool CanApplyStrip(bool cardVisible) => !((Ticker != null || StatusText.Length > 0) && cardVisible);

        /// <summary>
        /// Whether the card should be up: while it is due (<paramref name="due"/>) and a video is there to show
        /// (<paramref name="canShow"/>), and no status text is set. During a vote a card that is up keeps the rest of its
        /// time; otherwise the card only appears once the strip is gone.
        /// </summary>
        public bool ShouldShowCard(bool due, bool canShow, bool cardShowing, bool stripVisible)
        {
            if (!due || !canShow || StatusText.Length > 0)
                return false;

            return VoteRunning ? cardShowing : cardShowing || !stripVisible;
        }
    }
}

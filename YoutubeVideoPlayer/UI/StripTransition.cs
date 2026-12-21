using System;
using System.Drawing;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>What changed in one <see cref="StripTransition.Advance"/>.</summary>
    internal enum StripChange
    {
        /// <summary>Only the alphas or the size moved.</summary>
        None,

        /// <summary>The old content has faded out and the new one takes its place now (still invisible).</summary>
        Swapped,

        /// <summary>The pill has faded out completely: nothing is shown any more.</summary>
        Hidden
    }

    /// <summary>The result of one <see cref="StripTransition.Advance"/>.</summary>
    /// <param name="Seconds">The time since the previous step (the strip scrolls its ticker by it).</param>
    /// <param name="Change">Whether the shown content changed in this step.</param>
    /// <param name="Size">The size the pill has now; <c>null</c> leaves it as it is.</param>
    internal readonly record struct StripStep(double Seconds, StripChange Change, Size? Size);

    /// <summary>
    /// The animation of the strip at the bottom left, driven by elapsed time: switching to another content (a status text,
    /// a vote ticker, another vote) fades the old text out (<see cref="FadeDuration"/>), lets the new one take its place,
    /// resizes the pill with its bottom-left corner fixed (<see cref="ResizeDuration"/>, ease in-out) and fades the new
    /// text in. Appearing and disappearing, the whole pill fades in or out together with its text, at its size. An
    /// interrupted switch continues from the current alphas and size.
    /// </summary>
    /// <remarks>
    /// Apart from <see cref="TitleStrip"/>, which renders and draws the contents, so the phases can be tested without a
    /// window. It only knows the contents by their keys: another key is another content, which cross-fades; the same key
    /// changes in place. <c>null</c> is "nothing".
    /// </remarks>
    internal sealed class StripTransition
    {
        internal static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(150);
        internal static readonly TimeSpan ResizeDuration = TimeSpan.FromMilliseconds(200);

        private readonly TimeProvider _time;
        private long _lastTick;

        private Size _resizeFrom;
        private Size _resizeTo;
        private long _resizeStart;

        /// <param name="time">The clock the animation follows.</param>
        public StripTransition(TimeProvider time)
        {
            _time = time;
        }

        /// <summary>The key of what is shown; <c>null</c> while nothing is.</summary>
        public string? ShownKey { get; private set; }

        /// <summary>How visible the text (and the circle's icon) is: 0 (faded out) to 1.</summary>
        public double ContentAlpha { get; private set; }

        /// <summary>How visible the pill itself is: 0 to 1. It only fades when the strip appears or disappears.</summary>
        public double BoxAlpha { get; private set; }

        /// <summary>Whether the pill is on its way to another size.</summary>
        public bool IsResizing { get; private set; }

        /// <summary>Something else has to be shown than what is: the other content, another vote, or nothing.</summary>
        public bool IsSwitching(string? desiredKey) => ShownKey != desiredKey;

        /// <summary>
        /// Whether anything still moves: a switch, a resize, a pill that does not have the size of what it shows
        /// (<paramref name="target"/>), or a fade-in that is not complete.
        /// </summary>
        public bool IsAnimating(string? desiredKey, Size size, Size target) =>
            IsSwitching(desiredKey) || IsResizing || size != target || (ShownKey != null && (ContentAlpha < 1 || BoxAlpha < 1));

        /// <summary>
        /// Takes the current time as the start: the time the animation stood still (its frame clock was stopped) is not
        /// made up all at once.
        /// </summary>
        public void Restart() => _lastTick = _time.GetTimestamp();

        /// <summary>Moves the animation to the current time.</summary>
        /// <param name="desiredKey">The key of what should be shown; <c>null</c> for nothing.</param>
        /// <param name="size">The size the pill has now.</param>
        /// <param name="target">
        /// The size of what should be shown (for nothing: no width, the current height). Once nothing is switching any more,
        /// that is also the size of what is shown, towards which the pill resizes.
        /// </param>
        public StripStep Advance(string? desiredKey, Size size, Size target)
        {
            var now = _time.GetTimestamp();
            var seconds = Math.Max(0, _time.GetElapsedTime(_lastTick, now).TotalSeconds);
            _lastTick = now;
            var fadeStep = seconds / FadeDuration.TotalSeconds;

            if (IsSwitching(desiredKey) && desiredKey == null)
            {
                // Hiding: the pill fades out together with its text; both reach zero at the same moment, in place.
                IsResizing = false;
                var box = Math.Max(0, BoxAlpha - fadeStep);
                ContentAlpha = BoxAlpha > 0 ? ContentAlpha * box / BoxAlpha : 0;
                BoxAlpha = box;
                if (BoxAlpha <= 0)
                {
                    ContentAlpha = 0;
                    ShownKey = null;
                    return new StripStep(seconds, StripChange.Hidden, new Size(0, size.Height));
                }

                return new StripStep(seconds, StripChange.None, null);
            }

            if (IsSwitching(desiredKey))
            {
                // The old content fades out first; at zero the new one takes its place (still invisible).
                ContentAlpha = Math.Max(0, ContentAlpha - fadeStep);
                if (ContentAlpha > 0)
                    return new StripStep(seconds, StripChange.None, null);

                var appearing = ShownKey == null || BoxAlpha <= 0;
                ShownKey = desiredKey;
                if (!appearing)
                    return new StripStep(seconds, StripChange.Swapped, null);

                // Nothing was shown: the pill takes its size at once and fades in with its text.
                IsResizing = false;
                return new StripStep(seconds, StripChange.Swapped, target);
            }

            if (size != target || IsResizing)
                return new StripStep(seconds, StripChange.None, ResizeTowards(size, target, now));

            if (ShownKey != null && (ContentAlpha < 1 || BoxAlpha < 1))
            {
                ContentAlpha = Math.Min(1, ContentAlpha + fadeStep);
                BoxAlpha = Math.Min(1, BoxAlpha + fadeStep);
            }

            return new StripStep(seconds, StripChange.None, null);
        }

        /// <summary>
        /// The next size on the way to <paramref name="target"/>. A new target starts a new resize from the current size,
        /// so an interrupted one continues from where it is.
        /// </summary>
        private Size ResizeTowards(Size size, Size target, long now)
        {
            if (!IsResizing || _resizeTo != target)
            {
                IsResizing = true;
                _resizeFrom = size;
                _resizeTo = target;
                _resizeStart = now;
            }

            var progress = Math.Min(1, _time.GetElapsedTime(_resizeStart, now).TotalSeconds / ResizeDuration.TotalSeconds);
            var eased = progress < 0.5 ? 2 * progress * progress : 1 - Math.Pow(-2 * progress + 2, 2) / 2; // ease in-out
            if (progress >= 1)
                IsResizing = false;

            return new Size(
                (int)Math.Round(_resizeFrom.Width + (_resizeTo.Width - _resizeFrom.Width) * eased),
                (int)Math.Round(_resizeFrom.Height + (_resizeTo.Height - _resizeFrom.Height) * eased));
        }
    }
}

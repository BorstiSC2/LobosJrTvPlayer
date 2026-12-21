using System;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// How far the "now playing" card has opened and how visible it is, driven by elapsed time. It opens in phases: the
    /// circle pops up, the pill grows out of it to the right, the text fades in rising a little. It closes by fading out as
    /// a whole, as it is; once it is gone, the next opening starts from the circle again.
    /// </summary>
    /// <remarks>
    /// Apart from <see cref="NowPlayingCard"/>, which only lays out and draws what this class says, so the timing and the
    /// easing can be tested without a window. It knows nothing of pixels: the values are shares from 0 to 1.
    /// </remarks>
    internal sealed class CardAnimation
    {
        internal static readonly TimeSpan OpenDuration = TimeSpan.FromMilliseconds(550);
        internal static readonly TimeSpan CloseDuration = TimeSpan.FromMilliseconds(250);

        // The phases of the opening (0 = nothing, 1 = open). Closing fades the card as it is (see Opacity).
        private const double RingEnd = 0.35;     // the circle pops up (0 .. RingEnd)
        private const double GrowStart = 0.25;   // the pill grows to the right (GrowStart .. GrowEnd)
        private const double GrowEnd = 0.8;
        private const double TextStart = 0.7;    // the text fades in (TextStart .. 1)

        private readonly TimeProvider _time;
        private long _lastTick;

        /// <param name="time">The clock the animation follows.</param>
        public CardAnimation(TimeProvider time)
        {
            _time = time;
        }

        /// <summary>Whether the card should be open; it opens or closes towards that on every <see cref="Advance"/>.</summary>
        public bool Open { get; set; }

        /// <summary>How far it has opened: 0 to 1. Closing does not change it; the card fades out as it is.</summary>
        public double Progress { get; private set; }

        /// <summary>How visible the whole card is: 1, and falling to 0 while it closes.</summary>
        public double Opacity { get; private set; } = 1;

        /// <summary>Whether it still moves towards <see cref="Open"/>.</summary>
        public bool IsAnimating => Open ? Progress < 1 || Opacity < 1 : Progress > 0;

        /// <summary>Closed and gone: nothing to draw, and nothing will be until it opens again.</summary>
        public bool IsClosed => Progress <= 0 && !Open;

        /// <summary>How far the circle has popped up: 0 to 1 (the first phase of the opening).</summary>
        private double Pop => Phase(Progress, 0, RingEnd);

        /// <summary>How far the text has faded in: 0 to 1 (the last phase of the opening).</summary>
        private double TextPhase => Phase(Progress, TextStart, 1);

        /// <summary>The size of the circle (and the pill with it): from 0.4 with a slight overshoot to 1, so it "pops".</summary>
        public double CircleScale => 0.4 + 0.6 * EaseOutBack(Pop);

        /// <summary>How visible the pill and the circle are: they fade in while the circle pops, and out with the card.</summary>
        public double CircleAlpha => Math.Clamp(Pop * 2.5, 0, 1) * Opacity;

        /// <summary>How far the pill has grown from the circle's width to its full width: 0 to 1, eased.</summary>
        public double Grow => EaseOutCubic(Phase(Progress, GrowStart, GrowEnd));

        /// <summary>How visible the text is: it fades in at the end of the opening, and out with the card.</summary>
        public double TextAlpha => TextPhase * Opacity;

        /// <summary>
        /// How much of its rise the text still has before it: 1 when it starts to fade in (it comes up from below), 0 once
        /// it is in place. The card turns it into pixels.
        /// </summary>
        public double TextRise => 1 - EaseOutCubic(TextPhase);

        /// <summary>
        /// Takes the current time as the start: the time the animation stood still (its frame clock was stopped) is not
        /// made up all at once.
        /// </summary>
        public void Restart() => _lastTick = _time.GetTimestamp();

        /// <summary>Moves the animation to the current time.</summary>
        public void Advance()
        {
            var now = _time.GetTimestamp();
            var seconds = Math.Max(0, _time.GetElapsedTime(_lastTick, now).TotalSeconds);
            _lastTick = now;

            var fade = seconds / CloseDuration.TotalSeconds;
            if (Open)
            {
                // Opening, or coming back while it faded out: it continues from where it is.
                Progress = Math.Min(1, Progress + seconds / OpenDuration.TotalSeconds);
                Opacity = Math.Min(1, Opacity + fade);
            }
            else
            {
                // Closing: everything fades out together; once it is gone, the next opening starts from the circle.
                Opacity = Math.Max(0, Opacity - fade);
                if (Opacity <= 0)
                {
                    Progress = 0;
                    Opacity = 1;
                }
            }
        }

        private static double Phase(double progress, double start, double end) => Math.Clamp((progress - start) / (end - start), 0, 1);

        private static double EaseOutCubic(double x) => 1 - Math.Pow(1 - x, 3);

        /// <summary>Overshoots a little and settles: the circle "pops".</summary>
        private static double EaseOutBack(double x)
        {
            const double c1 = 1.70158;
            const double c3 = c1 + 1;
            return 1 + c3 * Math.Pow(x - 1, 3) + c1 * Math.Pow(x - 1, 2);
        }
    }
}

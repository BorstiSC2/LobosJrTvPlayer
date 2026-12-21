using System;
using System.ComponentModel;
using System.Drawing;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// The strip at the bottom left of the video, a pill like the "now playing" card: a status text ("Loading next
    /// video...") next to an orange circle with the play icon, or during a chat vote a ticker: the vote's icon in the
    /// circle, the options scrolling from right to left in the top row, and below them, standing still, "Vote · !vote 1–3 ·
    /// 1:20". Switching between the two cross-fades inside the pill: the old text fades out, the pill resizes, the
    /// new text fades in. Appearing and disappearing, the whole pill fades in or out with its text, at its size. Another
    /// ticker (another vote, or a vote whose options have just been found) cross-fades the
    /// same way; new counts or a new time in the same ticker do not.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A <see cref="LayeredOverlay"/>: see-through, with smooth round ends. Each text is rendered once into a bitmap when it
    /// changes; a frame only composes them. Frames come from a <see cref="FrameClock"/> (one per display refresh), which
    /// runs only while an animation runs or the ticker scrolls.
    /// </para>
    /// <para>
    /// The parts are apart: <see cref="StripTransition"/> says how visible the pill and its text are and how big the pill
    /// is; the contents (<see cref="TitleContent"/>, <see cref="TickerStripContent"/>, behind <see cref="IStripContent"/>)
    /// know their width, picture, rendering and drawing. This control decides what should be shown, applies the size and
    /// composes the frame.
    /// </para>
    /// <para>
    /// The ticker moves a whole number of pixels per refresh (<see cref="PixelsPerFrame"/>), so every frame moves it by the
    /// same distance; a refresh the UI thread missed is made up in the next frame. Fades and the resize follow elapsed time.
    /// </para>
    /// </remarks>
    public sealed class TitleStrip : LayeredOverlay
    {
        internal enum Content
        {
            None,
            Title,
            Ticker
        }

        internal static readonly TimeSpan FadeDuration = StripTransition.FadeDuration;
        internal static readonly TimeSpan ResizeDuration = StripTransition.ResizeDuration;

        /// <summary>The ticker's speed at 96 DPI; scaled with the display, and rounded to whole pixels per refresh.</summary>
        private const double BasePixelsPerSecond = 120;

        private readonly StripTransition _transition;
        private readonly FrameClock _clock;

        private readonly TitleContent _title = new();
        private readonly TickerStripContent _ticker = new();
        private int _availableWidth = 100;
        private Point _bottomLeft;

        private IStripContent? _shown;
        private double _frameDebt;
        private double? _frameRate;

        /// <param name="timeProvider">The clock for the animation; <see cref="TimeProvider.System"/> by default.</param>
        public TitleStrip(TimeProvider? timeProvider = null)
            : this(timeProvider, layered: true)
        {
        }

        /// <param name="timeProvider">The clock for the animation; <see cref="TimeProvider.System"/> by default.</param>
        /// <param name="layered"><c>false</c> makes a normal window, as where Windows does not allow a layered one.</param>
        internal TitleStrip(TimeProvider? timeProvider, bool layered)
            : base(layered, timeProvider)
        {
            _transition = new StripTransition(timeProvider ?? TimeProvider.System);
            Size = new Size(0, Style.PillHeight);

            _clock = new FrameClock(refreshes =>
            {
                Advance(refreshes);
                if (!IsLayered)
                    Update(); // paint now, before the compositor's next frame
            });
        }

        /// <summary>The video title (or a status such as "Loading next video..."); shown while no ticker runs.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Title
        {
            get => _title.Text;
            set
            {
                value ??= string.Empty;
                if (value == _title.Text)
                    return;

                _title.Text = value;
                if (_shown == _title && !IsSwitching)
                {
                    // A new title is not a transition: it replaces the old one at once.
                    Render(force: true);
                    if (!_transition.IsResizing)
                        ApplySize(TargetSize(_title));
                    Present();
                }

                Retarget();
            }
        }

        /// <summary>The picture next to the status text; <c>null</c> shows the play icon.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal AnimatedAvatar? TitleAvatar
        {
            get => _title.Avatar;
            set
            {
                _title.Avatar = value;
                UpdateShownAvatar();
            }
        }

        /// <summary>The picture of the vote ticker; <c>null</c> shows the vote's icon.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal AnimatedAvatar? TickerAvatar
        {
            get => _ticker.Avatar;
            set
            {
                _ticker.Avatar = value;
                UpdateShownAvatar();
            }
        }

        /// <summary>
        /// The overlay's <see cref="LayeredOverlay.Avatar"/> is the picture of what is shown: it changes together with the
        /// content (while the text is faded out), not before.
        /// </summary>
        private void UpdateShownAvatar()
        {
            if (_shown != null)
                Avatar = _shown.Avatar;
        }

        /// <summary>What the vote ticker shows; <c>null</c> shows the title.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public TickerContent? Ticker
        {
            get => _ticker.Ticker;
            set
            {
                if (value == _ticker.Ticker)
                    return;

                _ticker.Ticker = value;
                if (_shown == _ticker && !IsSwitching)
                {
                    // New counts or time: the items keep scrolling from where they are.
                    Render();
                    Present();
                }

                Retarget();
            }
        }

        /// <summary>The widest the strip may be (the ticker uses all of it).</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int AvailableWidth
        {
            get => _availableWidth;
            set
            {
                value = Math.Max(1, value);
                if (value == _availableWidth)
                    return;

                _availableWidth = value;
                Render(); // what depends on the width (the end ellipsis) is rendered again

                if (!IsAnimating)
                    ApplySize(TargetSize(_shown));
                Present();
                Retarget();
            }
        }

        /// <summary>Where the strip's bottom-left corner is; it grows upwards and to the right from there.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Point BottomLeft
        {
            get => _bottomLeft;
            set
            {
                _bottomLeft = value;
                ApplySize(Size);
            }
        }

        /// <summary>The display's refresh rate (measured by the frame clock; tests set it).</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal double FrameRate
        {
            get => _frameRate ?? _clock.FramesPerSecond;
            set => _frameRate = value;
        }

        /// <summary>How far the ticker moves per refresh: the same whole number of pixels every frame.</summary>
        internal int PixelsPerFrame => Math.Max(1, (int)Math.Round(BasePixelsPerSecond * DeviceDpi / 96.0 / FrameRate));

        internal Content Shown => _shown?.Kind ?? Content.None;

        /// <summary>How visible the text is: 0 (faded out) to 1.</summary>
        internal double ContentAlpha => _transition.ContentAlpha;

        /// <summary>How visible the pill itself is: 0 to 1. It only fades when the strip appears or disappears.</summary>
        internal double BoxAlpha => _transition.BoxAlpha;

        /// <summary>How far the ticker has scrolled since its text entered from the right (wraps after each loop).</summary>
        internal int ScrollOffset => _ticker.ScrollOffset;

        internal bool IsAnimating => _transition.IsAnimating(Desired?.Key, Size, TargetSize(_shown));

        internal bool IsClockRunning => _clock.IsRunning;

        /// <summary>What should be shown: a vote's ticker before the status text; <c>null</c> for nothing.</summary>
        private IStripContent? Desired =>
            _ticker.Ticker != null ? _ticker
            : _title.Text.Length > 0 ? _title
            : null;

        /// <summary>Something else has to be shown: the other content, or another ticker.</summary>
        private bool IsSwitching => _transition.IsSwitching(Desired?.Key);

        /// <summary>What the contents are measured and drawn with: the style, the widest the strip may be, its size now.</summary>
        private StripLayout Measures => new(Style, _availableWidth, Width, Height);

        /// <summary>The width the status text needs: the circle and the text.</summary>
        internal int TitleWidth(string title) => TitleContent.WidthFor(title, Measures);

        /// <summary>
        /// Moves the animation and the ticker to the current time. The frame clock passes the number of refreshes since
        /// the last frame; without it (tests), they are counted from the elapsed time.
        /// </summary>
        internal void Advance(int? refreshes = null)
        {
            var desired = Desired;
            var step = _transition.Advance(desired?.Key, Size, TargetSize(desired));
            switch (step.Change)
            {
                case StripChange.Swapped:
                    // The old content has faded out: the new one takes its place, from its beginning.
                    _shown?.Leave();
                    _shown = desired;
                    UpdateShownAvatar();
                    _frameDebt = 0;
                    Render();
                    break;

                case StripChange.Hidden:
                    _shown?.Leave();
                    _shown = null;
                    break;
            }

            if (step.Size is { } size)
                ApplySize(size);

            if (_shown is { Scrolls: true } shown)
                shown.Scroll((refreshes ?? RefreshesIn(step.Seconds)) * PixelsPerFrame, Measures);

            if (_shown == null && desired == null && Width == 0)
                Visible = false;

            Present();
            if (!IsAnimating && _shown?.Scrolls != true)
                _clock.Stop();
        }

        private void Retarget()
        {
            var desired = Desired;
            if (desired != null)
                Visible = true;

            if ((IsAnimating || desired?.Scrolls == true) && !_clock.IsRunning)
            {
                _transition.Restart();
                _frameDebt = 0;
                _clock.Start();
            }
        }

        /// <summary>Whole refreshes in <paramref name="seconds"/>; the fraction is carried over, so nothing is lost.</summary>
        private int RefreshesIn(double seconds)
        {
            var exact = _frameDebt + seconds * FrameRate;
            var refreshes = Math.Max(0, (int)Math.Round(exact));
            _frameDebt = exact - refreshes;
            return refreshes;
        }

        /// <summary>The size of the pill for a content; for none, no width at the current height.</summary>
        private Size TargetSize(IStripContent? content) =>
            content == null ? new Size(0, Height) : new Size(content.TargetWidth(Measures), Style.PillHeight);

        private void ApplySize(Size size) =>
            SetBounds(_bottomLeft.X, Math.Max(0, _bottomLeft.Y - size.Height), size.Width, size.Height);

        /// <summary>
        /// Renders what is shown once, on transparent, so a frame only has to compose it: the parts whose content did not
        /// change are kept (unless <paramref name="force"/>).
        /// </summary>
        private void Render(bool force = false) => _shown?.Render(Measures, force);

        /// <summary>A new DPI: everything is rendered again.</summary>
        private protected override void OnStyleChanged()
        {
            Render(force: true);
            if (!IsAnimating)
                ApplySize(TargetSize(_shown));
        }

        private protected override void DrawFrame(Graphics g)
        {
            var boxAlpha = _transition.BoxAlpha;
            if (boxAlpha <= 0)
                return;

            var style = Style;
            OverlayStyle.FillPill(g, new RectangleF(0, 0, Width, Height), boxAlpha);
            var circle = style.Circle(Height);
            OverlayStyle.FillCircle(g, circle, boxAlpha);

            var alpha = _transition.ContentAlpha;
            if (alpha > 0)
                _shown?.Draw(g, Measures, circle, Avatar, AvatarFrame, alpha);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _clock.Dispose();
                _title.Dispose();
                _ticker.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

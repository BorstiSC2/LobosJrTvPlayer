using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>What the "now playing" card shows.</summary>
    public sealed record NowPlayingCardContent(string Title, TimeSpan Position, TimeSpan? Length);

    /// <summary>
    /// The "now playing" card at the bottom left of the video, a pill: at its left an orange circle with the play icon and
    /// a ring that fills with the position, at its right the title and, below it, "Now playing · 12:04 / 45:10". It
    /// opens in place: the circle pops up, the pill grows out of it to the right, the text fades in. It closes by fading
    /// out as a whole (pill, circle and text together). When it is due is up to <see cref="NowPlayingSchedule"/> and the
    /// form.
    /// </summary>
    /// <remarks>
    /// A <see cref="LayeredOverlay"/>: see-through, with smooth round ends. The window always has the full size; the
    /// animation is drawn into it. The text is rendered once per content (about once a second while it is up); a frame
    /// only composes the pill, the circle and the text. Frames come from a <see cref="FrameClock"/>, which runs only while
    /// it moves. How far it has opened and how visible it is comes from a <see cref="CardAnimation"/>; this control only
    /// lays the card out and draws it.
    /// </remarks>
    public sealed class NowPlayingCard : LayeredOverlay
    {
        internal static readonly TimeSpan OpenDuration = CardAnimation.OpenDuration;
        internal static readonly TimeSpan CloseDuration = CardAnimation.CloseDuration;

        internal const string Label = "Now playing";

        private readonly CardAnimation _animation;
        private readonly FrameClock _clock;

        private NowPlayingCardContent? _content;
        private bool _showing;
        private int _availableWidth = 100;
        private Point _bottomLeft;

        private Bitmap? _text;       // title and second row, on transparent
        private string? _textKey;

        /// <param name="timeProvider">The clock for the animation; <see cref="TimeProvider.System"/> by default.</param>
        public NowPlayingCard(TimeProvider? timeProvider = null)
            : this(timeProvider, layered: true)
        {
        }

        /// <param name="timeProvider">The clock for the animation; <see cref="TimeProvider.System"/> by default.</param>
        /// <param name="layered">
        /// <c>false</c> makes a normal window, as where Windows does not allow a layered one (tests; the test host allows it).
        /// </param>
        internal NowPlayingCard(TimeProvider? timeProvider, bool layered)
            : base(layered, timeProvider)
        {
            _animation = new CardAnimation(timeProvider ?? TimeProvider.System);
            _clock = new FrameClock(_ =>
            {
                Advance();
                if (!IsLayered)
                    Update(); // paint now, before the compositor's next frame
            });
        }

        /// <summary>The video, its position and length; <c>null</c> shows nothing.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public NowPlayingCardContent? Content
        {
            get => _content;
            set
            {
                if (value == _content)
                    return;

                _content = value;
                Relayout(); // a new title may change the width
                Retarget();
            }
        }

        /// <summary>
        /// Gives the card its picture each time it opens (<see cref="AvatarSet.NextCurrent"/>); without one, or when it
        /// gives none, the card shows the play icon.
        /// </summary>
        [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Func<AnimatedAvatar?>? NextAvatar { get; set; }

        /// <summary>Whether the card should be up; it opens or closes to that state.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Showing
        {
            get => _showing;
            set
            {
                if (value == _showing)
                    return;

                _showing = value;
                Retarget();
            }
        }

        /// <summary>The widest the card may be.</summary>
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
                Relayout();
            }
        }

        /// <summary>Where the card's bottom-left corner is.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Point BottomLeft
        {
            get => _bottomLeft;
            set
            {
                _bottomLeft = value;
                ApplyBounds();
            }
        }

        /// <summary>How far it has opened: 0 to 1. Closing does not change it; the card fades out as it is.</summary>
        internal double Progress => _animation.Progress;

        /// <summary>How visible the whole card is: 1, and falling to 0 while it closes.</summary>
        internal double Opacity => _animation.Opacity;

        internal bool IsAnimating => _animation.IsAnimating;

        internal bool IsClockRunning => _clock.IsRunning;

        /// <summary>How wide the pill is drawn right now: the circle's width when it starts, <see cref="CardWidth"/> once open.</summary>
        internal int PillWidth => (int)Math.Round(CardHeight + (CardWidth - CardHeight) * _animation.Grow);

        /// <summary>What the card shows, as one line (tests).</summary>
        internal string PlainText => _content == null ? string.Empty : $"{Label} · {TimeText(_content)} | {_content.Title}";

        internal int CardHeight => Style.PillHeight;

        private int TextLeft => Style.TextLeft(CardHeight);

        private int TextRight => Style.TextRight(CardHeight);

        private int TextWidth => Math.Max(0, CardWidth - TextLeft - TextRight);

        /// <summary>The width of the card for its title: at least <c>280</c> px (scaled), at most <see cref="AvailableWidth"/>.</summary>
        internal int CardWidth
        {
            get
            {
                var style = Style;
                var minimum = Math.Min(_availableWidth, style.Scale(280));
                if (_content is not { } content)
                    return minimum;

                // The time is measured with zeros, so the width does not change every second.
                var time = new string(TimeText(content).Select(c => char.IsDigit(c) ? '0' : c).ToArray());
                var text = Math.Max(OverlayStyle.Measure(content.Title, style.Title), OverlayStyle.Measure(SecondRow(time), style.Caption));
                return Math.Min(_availableWidth, Math.Max(minimum, TextLeft + text + TextRight));
            }
        }

        /// <summary><c>12:04 / 45:10</c>, or the position alone when the length is unknown.</summary>
        internal static string TimeText(NowPlayingCardContent content)
        {
            if (content.Length is not { } length || length <= TimeSpan.Zero)
                return PositionText.Format(content.Position);

            var position = content.Position > length ? length : content.Position;
            return $"{PositionText.Format(position)} / {PositionText.Format(length)}";
        }

        private static string SecondRow(string time) => $"{Label} · {time}";

        private static double Share(NowPlayingCardContent content) =>
            content.Length is { } length && length > TimeSpan.Zero
                ? Math.Clamp(content.Position.TotalSeconds / length.TotalSeconds, 0, 1)
                : -1;

        /// <summary>
        /// Moves the animation to the current time. The frame clock calls it once per refresh; tests call it themselves.
        /// </summary>
        internal void Advance()
        {
            _animation.Advance();

            Present();
            if (_animation.IsClosed)
                Visible = false;

            if (!_animation.IsAnimating)
                _clock.Stop();
        }

        /// <summary>A new content or <see cref="Showing"/>: the card opens (or closes) towards it.</summary>
        private void Retarget()
        {
            _animation.Open = _showing && _content != null;
            if (_animation.Open && !Visible)
            {
                if (NextAvatar != null)
                    Avatar = NextAvatar();
                Present(); // nothing to see yet, but no stale frame either
                Visible = true;
            }

            if (_animation.IsAnimating && !_clock.IsRunning)
            {
                _animation.Restart();
                _clock.Start();
            }
        }

        /// <summary>A new size or content: new bounds, text and frame.</summary>
        private void Relayout()
        {
            ApplyBounds();
            RenderText();
            Present();
        }

        private void ApplyBounds()
        {
            var height = CardHeight;
            SetBounds(_bottomLeft.X, Math.Max(0, _bottomLeft.Y - height), CardWidth, height);
        }

        /// <summary>The title and the second row, on transparent. Only again when it would look different.</summary>
        private void RenderText()
        {
            if (_content is not { } content || TextWidth <= 0)
            {
                _text?.Dispose();
                _text = null;
                _textKey = null;
                return;
            }

            var style = Style;
            var width = TextWidth;
            var time = TimeText(content);
            var key = $"{content.Title}|{time}|{width}|{DeviceDpi}";
            if (key == _textKey)
                return;

            var titleHeight = style.Title.Height;
            var rowHeight = style.Caption.Height;
            var top = (CardHeight - titleHeight - rowHeight) / 2;

            var bitmap = new Bitmap(width, CardHeight, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                OverlayStyle.DrawText(g, content.Title, style.Title, Color.White, new RectangleF(0, top, width, titleHeight), ellipsis: true);

                var label = Label + " · ";
                var x = OverlayStyle.Measure(label, style.Caption);
                var row = new RectangleF(0, top + titleHeight, width, rowHeight);
                OverlayStyle.DrawText(g, label, style.Caption, OverlayStyle.AccentSoft, row);
                OverlayStyle.DrawText(g, time, style.Caption, OverlayStyle.Muted, row with { X = x, Width = Math.Max(0, width - x) }, ellipsis: true);
            }

            _text?.Dispose();
            _text = bitmap;
            _textKey = key;
        }

        private protected override void OnStyleChanged()
        {
            _textKey = null;
            ApplyBounds();
            RenderText();
        }

        private protected override void DrawFrame(Graphics g)
        {
            if (_animation.Progress <= 0 || _content is not { } content)
                return;

            var style = Style;
            var height = CardHeight;
            var scale = (float)_animation.CircleScale;
            var alpha = _animation.CircleAlpha;
            var pill = PillWidth;

            // The pill and the circle grow out of the circle's middle.
            var state = g.Save();
            var centre = height / 2f;
            g.TranslateTransform(centre, centre);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-centre, -centre);

            OverlayStyle.FillPill(g, new RectangleF(0, 0, pill, height), alpha);
            var circle = style.Circle(height);
            var share = Share(content);
            if (Avatar is { } avatar)
            {
                style.DrawAvatar(g, circle, avatar, AvatarFrame, alpha);
                if (share >= 0)
                    style.DrawEdgeRing(g, circle, share, alpha);
            }
            else
            {
                OverlayStyle.FillCircle(g, circle, alpha);
                if (share >= 0)
                    style.DrawRing(g, circle, share, alpha);
                style.DrawPlay(g, circle, alpha);
            }

            g.Restore(state);

            var textAlpha = _animation.TextAlpha;
            if (textAlpha > 0 && _text is { } bitmap)
            {
                var rise = (int)Math.Round(style.Scale(4) * _animation.TextRise);
                using var attributes = new ImageAttributes();
                attributes.SetColorMatrix(new ColorMatrix { Matrix33 = (float)textAlpha });
                g.SetClip(new Rectangle(0, 0, Math.Max(0, pill - TextRight / 2), height));
                g.DrawImage(bitmap, new Rectangle(TextLeft, rise, bitmap.Width, bitmap.Height),
                    0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, attributes);
                g.ResetClip();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _clock.Dispose();
                _text?.Dispose();
                _text = null;
            }

            base.Dispose(disposing);
        }
    }
}

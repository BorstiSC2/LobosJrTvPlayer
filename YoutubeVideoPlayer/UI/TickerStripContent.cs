using System;
using System.Drawing;
using System.Linq;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// The strip's vote ticker: the vote's icon (or its picture) in the circle, the options scrolling from right to left in
    /// the top row and disappearing at the circle, and below them, standing still, the caption "Vote · !vote 1–3 · 1:20".
    /// It takes all the width the strip may have.
    /// </summary>
    /// <remarks>
    /// The caption row and the items are each rendered once into a bitmap; a part is only rendered again when what it
    /// shows changes (the time every second, the items on a new tally). How far the items move per frame is up to the strip
    /// (<see cref="TitleStrip.PixelsPerFrame"/>); this class only keeps where they are.
    /// </remarks>
    internal sealed class TickerStripContent : IStripContent
    {
        private TickerContent? _ticker;
        private string _key = string.Empty;

        // The standing part (the caption row) and the body (the items that scroll), each on transparent; the keys say what
        // they show, so an unchanged part is not rendered again.
        private Bitmap? _standing;
        private Bitmap? _body;
        private string? _standingKey;
        private string? _bodyKey;
        private int _scrollOffset;

        /// <summary>What the ticker shows; the strip only shows it while it is set.</summary>
        public TickerContent? Ticker
        {
            get => _ticker;
            set
            {
                _ticker = value;
                _key = "ticker\n" + TickerKey(value);
            }
        }

        public AnimatedAvatar? Avatar { get; set; }

        public TitleStrip.Content Kind => TitleStrip.Content.Ticker;

        /// <summary>
        /// Which ticker it is: the badge and the items, without counts and time. A ticker with another key is another vote
        /// (or its options have just been found) and cross-fades; one with the same key only changes in place.
        /// </summary>
        public string Key => _key;

        public bool Scrolls => true;

        /// <summary>How far the items have scrolled since they entered from the right (wraps after each loop).</summary>
        public int ScrollOffset => _scrollOffset;

        private static string TickerKey(TickerContent? ticker) =>
            ticker == null
                ? string.Empty
                : string.Join("\n", new[] { ticker.Icon.ToString(), ticker.Label, ticker.Lead ?? "", ticker.Hint ?? "" }
                    .Concat(ticker.Items.Select(i => $"{i.Number} {i.Text}")));

        public int TargetWidth(StripLayout layout) => layout.AvailableWidth;

        /// <summary>Where the items scroll: from right of the circle to just before the round end.</summary>
        private static int ScrollLeft(StripLayout layout) => layout.TextLeft;

        private static int ScrollWidth(StripLayout layout) => Math.Max(0, layout.Width - layout.Style.Scale(16) - ScrollLeft(layout));

        /// <summary>The items and the gap before they start again.</summary>
        private int LoopLength(StripLayout layout) =>
            (_body?.Width ?? 0) + Math.Max(layout.Style.Scale(50), ScrollWidth(layout) / 3);

        /// <summary>The rows of the ticker: the items, and the caption below them; together centred in the pill.</summary>
        private static (int Top, int Height, int CaptionTop, int CaptionHeight) Rows(StripLayout layout)
        {
            var top = layout.Style.Title.Height;
            var caption = layout.Style.Caption.Height;
            var y = (layout.PillHeight - top - caption) / 2;
            return (y, top, y + top, caption);
        }

        public void Render(StripLayout layout, bool force)
        {
            var style = layout.Style;
            string? standingKey = null, bodyKey = null;
            Func<Bitmap?>? standing = null, body = null;

            if (_ticker is { } ticker)
            {
                var rows = Rows(layout);
                var caption = Caption(ticker);
                var captionWidth = Math.Max(0, layout.AvailableWidth - layout.TextLeft - layout.TextRight);
                standingKey = $"{caption.Label}|{caption.Details}|{captionWidth}";
                standing = () => StripBitmaps.Render(captionWidth, rows.CaptionHeight, g =>
                {
                    var label = caption.Details.Length == 0 ? caption.Label : caption.Label + " · ";
                    var x = OverlayStyle.Measure(label, style.Caption);
                    var row = new RectangleF(0, 0, captionWidth, rows.CaptionHeight);
                    OverlayStyle.DrawText(g, label, style.Caption, OverlayStyle.AccentSoft, row, ellipsis: true);
                    OverlayStyle.DrawText(g, caption.Details, style.Caption, OverlayStyle.Muted,
                        row with { X = x, Width = Math.Max(0, captionWidth - x) }, ellipsis: true);
                });
                bodyKey = string.Join("|", ticker.Items.Select(i => i.ToString())) + "|" + ticker.Lead;
                body = () => StripBitmaps.Render(BodyWidth(style, ticker), rows.Height, g => DrawBody(g, style, ticker, rows.Height));
            }

            if (force || standingKey != _standingKey)
            {
                _standing?.Dispose();
                _standing = standing?.Invoke();
                _standingKey = standingKey;
            }

            if (force || bodyKey != _bodyKey)
            {
                _body?.Dispose();
                _body = body?.Invoke();
                _bodyKey = bodyKey;
            }
        }

        public void Scroll(int pixels, StripLayout layout)
        {
            _scrollOffset += pixels;

            // Once the items have run through completely, they start over one loop further on.
            var loop = LoopLength(layout);
            while (loop > 0 && ScrollWidth(layout) - _scrollOffset <= -loop)
                _scrollOffset -= loop;
        }

        public void Leave()
        {
            _standing?.Dispose();
            _standing = null;
            _standingKey = null;
            _body?.Dispose();
            _body = null;
            _bodyKey = null;
            _scrollOffset = 0;
        }

        public void Draw(Graphics g, StripLayout layout, RectangleF circle, AnimatedAvatar? avatar, int avatarFrame, double alpha)
        {
            if (_ticker is not { } ticker)
                return;

            // The vote's avatar stays while the ticker cross-fades; only an icon fades with the text.
            var style = layout.Style;
            if (avatar != null)
                style.DrawAvatar(g, circle, avatar, avatarFrame);
            else
                OverlayStyle.DrawGlyph(g, ticker.Icon, style.LargeIcon, circle, alpha);
            var rows = Rows(layout);

            // The items scroll from the right end to the circle, where they disappear.
            if (_body is { } body)
            {
                var loop = LoopLength(layout);
                var left = ScrollLeft(layout);
                var width = ScrollWidth(layout);
                g.SetClip(new Rectangle(left, 0, width, layout.Height));
                for (var x = left + width - _scrollOffset; x < left + width && loop > 0; x += loop)
                {
                    if (x + body.Width > left)
                        StripBitmaps.Draw(g, body, x, rows.Top, alpha);
                }

                g.ResetClip();
            }

            if (_standing is { } standing)
            {
                g.SetClip(new Rectangle(0, 0, Math.Max(0, layout.Width - layout.TextRight / 2), layout.Height));
                StripBitmaps.Draw(g, standing, layout.TextLeft, rows.CaptionTop, alpha);
                g.ResetClip();
            }
        }

        /// <summary>
        /// The caption row: the vote's word ("Vote", "Skip this video?") and, muted, what to type and the time left. The time
        /// is at the end: it may only be known a few seconds after the ticker appears, and must not push the rest aside.
        /// </summary>
        private static (string Label, string Details) Caption(TickerContent ticker) =>
            (ticker.Label, string.Join(" · ", new[] { ticker.Hint, ticker.Time }.Where(part => !string.IsNullOrEmpty(part))));

        private static int BodyWidth(OverlayStyle style, TickerContent ticker)
        {
            var space = style.Scale(14);
            var width = ticker.Items.Sum(style.ItemWidth);
            if (ticker.Lead != null)
                width += space + OverlayStyle.Measure(ticker.Lead, style.Text) + space;
            return width;
        }

        private static void DrawBody(Graphics g, OverlayStyle style, TickerContent ticker, int height)
        {
            var space = style.Scale(14);
            var x = 0;
            if (ticker.Lead != null)
            {
                var width = OverlayStyle.Measure(ticker.Lead, style.Text);
                OverlayStyle.DrawText(g, ticker.Lead, style.Text, OverlayStyle.Muted, new RectangleF(x + space, 0, width + 1, height));
                x += space + width + space;
            }

            foreach (var item in ticker.Items)
                x += style.DrawItem(g, x, 0, height, item);
        }

        public void Dispose() => Leave();
    }
}

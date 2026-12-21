using System;
using System.Drawing;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// The strip's status text ("Loading next video..."): the play icon (or its picture) in the circle and the text in
    /// one line, with an end ellipsis when it does not fit. A new text is not a switch: it replaces the old one in place.
    /// </summary>
    internal sealed class TitleContent : IStripContent
    {
        private Bitmap? _body;
        private string? _bodyKey;

        /// <summary>The text; the strip only shows it while it is not empty.</summary>
        public string Text { get; set; } = string.Empty;

        public AnimatedAvatar? Avatar { get; set; }

        public TitleStrip.Content Kind => TitleStrip.Content.Title;

        /// <summary>Always the same: a new text changes in place.</summary>
        public string Key => "title";

        public bool Scrolls => false;

        /// <summary>The width a text needs: the circle and the text.</summary>
        public static int WidthFor(string text, StripLayout layout) =>
            layout.TextLeft + OverlayStyle.Measure(text, layout.Style.Title) + layout.TextRight;

        public int TargetWidth(StripLayout layout) => Math.Min(layout.AvailableWidth, WidthFor(Text, layout));

        public void Render(StripLayout layout, bool force)
        {
            var style = layout.Style;
            var height = layout.PillHeight;
            var text = Text;
            var textWidth = Math.Max(0, TargetWidth(layout) - layout.TextLeft - layout.TextRight);
            var key = $"{text}|{textWidth}";
            if (!force && key == _bodyKey)
                return;

            _body?.Dispose();
            _body = StripBitmaps.Render(textWidth, height, g =>
                OverlayStyle.DrawText(g, text, style.Title, Color.White, new RectangleF(0, 0, textWidth, height), ellipsis: true));
            _bodyKey = key;
        }

        public void Scroll(int pixels, StripLayout layout)
        {
        }

        public void Leave()
        {
            _body?.Dispose();
            _body = null;
            _bodyKey = null;
        }

        public void Draw(Graphics g, StripLayout layout, RectangleF circle, AnimatedAvatar? avatar, int avatarFrame, double alpha)
        {
            if (avatar != null)
                layout.Style.DrawAvatar(g, circle, avatar, avatarFrame);
            else
                layout.Style.DrawPlay(g, circle, alpha);

            if (_body is { } body)
            {
                g.SetClip(new Rectangle(0, 0, Math.Max(0, layout.Width - layout.TextRight / 2), layout.Height));
                StripBitmaps.Draw(g, body, layout.TextLeft, 0, alpha);
                g.ResetClip();
            }
        }

        public void Dispose() => Leave();
    }
}

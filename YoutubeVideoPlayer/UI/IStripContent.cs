using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// The measures the strip's contents are laid out with: the style (DPI), the widest the strip may be, and the size the
    /// pill has right now (it differs from the content's own width while the pill resizes).
    /// </summary>
    internal readonly record struct StripLayout(OverlayStyle Style, int AvailableWidth, int Width, int Height)
    {
        public int PillHeight => Style.PillHeight;

        /// <summary>Where the text starts: right of the circle.</summary>
        public int TextLeft => Style.TextLeft(PillHeight);

        /// <summary>The space right of the text, before the round end.</summary>
        public int TextRight => Style.TextRight(PillHeight);
    }

    /// <summary>
    /// One kind of content of the <see cref="TitleStrip"/> (the status text, the vote ticker): it knows its width, its
    /// picture, how to render its text once and how to draw it into a frame. The strip only fades, resizes and composes,
    /// so another kind of content is another class, not a change in the strip.
    /// </summary>
    internal interface IStripContent : IDisposable
    {
        /// <summary>Which kind it is (tests read it through <see cref="TitleStrip.Shown"/>).</summary>
        TitleStrip.Content Kind { get; }

        /// <summary>
        /// Which content it is: another key cross-fades (the old text fades out, the new one in); a change that keeps the
        /// key (a new status text, new counts or time) changes in place.
        /// </summary>
        string Key { get; }

        /// <summary>The picture in the circle while it is shown; <c>null</c> shows the content's icon.</summary>
        AnimatedAvatar? Avatar { get; }

        /// <summary>Whether it moves by itself while it is shown, so the strip's frame clock has to keep running.</summary>
        bool Scrolls { get; }

        /// <summary>The width the pill takes for it.</summary>
        int TargetWidth(StripLayout layout);

        /// <summary>
        /// Renders its text once, on transparent, so a frame only has to compose it: a part whose content did not change
        /// is kept (unless <paramref name="force"/>, after a DPI change).
        /// </summary>
        void Render(StripLayout layout, bool force);

        /// <summary>Moves it by <paramref name="pixels"/> (only a content that <see cref="Scrolls"/>).</summary>
        void Scroll(int pixels, StripLayout layout);

        /// <summary>It is no longer shown: drops what it rendered, and starts from the beginning when it is shown again.</summary>
        void Leave();

        /// <summary>Draws the icon in the circle and the text, at <paramref name="alpha"/>; the pill is already drawn.</summary>
        /// <param name="avatar">The overlay's picture; drawn instead of the icon, and it does not fade with the text.</param>
        void Draw(Graphics g, StripLayout layout, RectangleF circle, AnimatedAvatar? avatar, int avatarFrame, double alpha);
    }

    /// <summary>The bitmaps the strip's contents render their text into, and draw from.</summary>
    internal static class StripBitmaps
    {
        /// <summary>A bitmap of the given size, cleared to transparent and drawn by <paramref name="draw"/>; none when empty.</summary>
        public static Bitmap? Render(int width, int height, Action<Graphics> draw)
        {
            if (width <= 0 || height <= 0)
                return null;

            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                draw(g);
            }

            return bitmap;
        }

        public static void Draw(Graphics g, Bitmap bitmap, int x, int y, double alpha)
        {
            // Pixel rectangles on both sides: the bitmap's own DPI must not scale it.
            var target = new Rectangle(x, y, bitmap.Width, bitmap.Height);
            if (alpha >= 1)
            {
                g.DrawImage(bitmap, target, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
                return;
            }

            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix { Matrix33 = (float)alpha });
            g.DrawImage(bitmap, target, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, attributes);
        }
    }
}

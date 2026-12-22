using System;
using System.Globalization;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// The signed times of <see cref="AudioCueEntry.Offset"/>: <c>0:30</c>, <c>-5:00</c>, <c>+1:02:03</c>, or plain seconds
    /// (<c>90</c>, <c>-2.5</c>). Written in the format of <see cref="PositionText"/>.
    /// </summary>
    public static class CueOffset
    {
        /// <summary>Reads an offset; <c>false</c> for anything that is not a time (empty counts as 0).</summary>
        public static bool TryParse(string? text, out TimeSpan offset)
        {
            offset = TimeSpan.Zero;
            var value = (text ?? string.Empty).Trim();
            if (value.Length == 0)
                return true;

            var sign = 1;
            if (value[0] is '-' or '+')
            {
                sign = value[0] == '-' ? -1 : 1;
                value = value.Substring(1).Trim();
            }

            if (value.Length == 0)
                return false;

            var parts = value.Split(':');
            if (parts.Length > 3)
                return false;

            double seconds = 0;
            for (var i = 0; i < parts.Length; i++)
            {
                var last = i == parts.Length - 1;
                if (last)
                {
                    if (!double.TryParse(parts[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var s) || s < 0)
                        return false;
                    // In m:ss the seconds stay below a minute; plain seconds may be any number.
                    if (parts.Length > 1 && s >= 60)
                        return false;
                    seconds += s;
                }
                else
                {
                    if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                        return false;
                    // Minutes of h:mm:ss stay below an hour.
                    if (parts.Length == 3 && i == 1 && n >= 60)
                        return false;
                    seconds = (seconds + n) * 60;
                }
            }

            if (seconds > TimeSpan.FromDays(1).TotalSeconds)
                return false;

            offset = TimeSpan.FromSeconds(sign * seconds);
            return true;
        }

        /// <summary><c>0:00</c>, <c>0:30</c>, <c>-5:00</c>, <c>1:02:03</c>.</summary>
        public static string Format(TimeSpan offset)
        {
            var rounded = TimeSpan.FromSeconds(Math.Round(offset.TotalSeconds));
            var text = PositionText.Format(rounded.Duration());
            return rounded < TimeSpan.Zero ? "-" + text : text;
        }
    }
}

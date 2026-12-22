using System;
using System.Globalization;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>A cue's timing in words, for the editor's list and the player's log ("5:00 before the end").</summary>
    public static class CueTimingText
    {
        public static string Describe(AudioCueEntry entry)
        {
            var info = CueEventCatalog.TryGet(entry.Event, out var known) ? known : null;
            if (entry.Anchor == CueAnchor.Percent)
            {
                return entry.Percent is { } percent
                    ? $"At {percent.ToString("0.#", CultureInfo.InvariantCulture)}%"
                    : "At ?%";
            }

            if (!CueOffset.TryParse(entry.Offset, out var offset))
                return $"Invalid time '{entry.Offset}'";

            var amount = CueOffset.Format(offset.Duration());
            string text;
            if (info is { IsPoint: true })
                text = offset == TimeSpan.Zero ? "When it happens" : $"{amount} after it happens";
            else if (entry.Anchor == CueAnchor.Start)
                text = offset == TimeSpan.Zero ? "At the start" : $"{amount} after the start";
            else if (offset == TimeSpan.Zero)
                text = "At the end";
            else
                text = offset < TimeSpan.Zero ? $"{amount} before the end" : $"{amount} after the end";

            return entry.Outcome == CueOutcome.Any ? text : $"{text} ({entry.Outcome.ToString().ToLowerInvariant()})";
        }
    }
}

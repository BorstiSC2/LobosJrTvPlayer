using System;
using System.Collections.Generic;
using System.IO;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// The rules for one cue, as sentences for the editor and the player's log. A cue with problems is not played (the
    /// player) and cannot be saved (the editor).
    /// </summary>
    public static class AudioCueValidator
    {
        /// <summary>The longest fade, in milliseconds.</summary>
        public const int MaxFadeMs = 60_000;

        /// <param name="paths">To check that the file exists; <c>null</c> leaves that out.</param>
        public static IReadOnlyList<string> Validate(AudioCueEntry entry, AudioCuePaths? paths = null)
        {
            var problems = new List<string>();

            if (!CueEventCatalog.TryGet(entry.Event, out var info))
            {
                problems.Add($"Unknown event '{entry.Event}'.");
                return problems;
            }

            if (!info.Supports(entry.Anchor))
                problems.Add($"\"{info.DisplayName}\" has no {AnchorName(entry.Anchor)}.");

            if (entry.Anchor == CueAnchor.Percent)
            {
                if (entry.Percent is not { } percent || double.IsNaN(percent) || percent < 0 || percent > 100)
                    problems.Add("The percentage must be between 0 and 100.");
            }
            else if (!CueOffset.TryParse(entry.Offset, out var offset))
            {
                problems.Add($"The offset '{entry.Offset}' is not a time like 0:30 or -5:00.");
            }
            else if (entry.Anchor == CueAnchor.Start && offset < TimeSpan.Zero)
            {
                problems.Add("A time before the start is not possible; use a positive offset.");
            }
            else if (entry.Anchor == CueAnchor.End && offset < TimeSpan.Zero && !info.KnowsLength)
            {
                problems.Add($"The end of \"{info.DisplayName}\" is not known in advance; use 0:00 or a positive offset.");
            }

            if (entry.Outcome != CueOutcome.Any)
            {
                if (!info.HasOutcome)
                    problems.Add($"\"{info.DisplayName}\" has no result to wait for.");
                else if (entry.Anchor != CueAnchor.End || (CueOffset.TryParse(entry.Offset, out var o) && o < TimeSpan.Zero))
                    problems.Add("A result is only known at the end: use the end with 0:00 or a positive offset.");
            }

            if (string.IsNullOrWhiteSpace(entry.File))
                problems.Add("No audio file is chosen.");
            else if (paths != null && !FileExists(paths, entry.File))
                problems.Add($"The audio file '{entry.File}' does not exist.");

            CheckRange(problems, "volume", entry.Volume, 0, 100);
            CheckRange(problems, "fade-in", entry.FadeInMs, 0, MaxFadeMs);
            CheckRange(problems, "fade-out", entry.FadeOutMs, 0, MaxFadeMs);
            CheckRange(problems, "background volume", entry.BackgroundVolumePercent, 0, 100);
            CheckRange(problems, "background fade-out", entry.BackgroundFadeOutMs, 0, MaxFadeMs);
            CheckRange(problems, "background fade-in", entry.BackgroundFadeInMs, 0, MaxFadeMs);
            return problems;
        }

        /// <summary>Clamps the defaults to their ranges (they have no "problems": a wrong value just becomes the nearest right one).</summary>
        public static void Normalize(AudioCueDefaults defaults)
        {
            defaults.Volume = Math.Clamp(defaults.Volume, 0, 100);
            defaults.FadeInMs = Math.Clamp(defaults.FadeInMs, 0, MaxFadeMs);
            defaults.FadeOutMs = Math.Clamp(defaults.FadeOutMs, 0, MaxFadeMs);
            defaults.BackgroundVolumePercent = Math.Clamp(defaults.BackgroundVolumePercent, 0, 100);
            defaults.BackgroundFadeOutMs = Math.Clamp(defaults.BackgroundFadeOutMs, 0, MaxFadeMs);
            defaults.BackgroundFadeInMs = Math.Clamp(defaults.BackgroundFadeInMs, 0, MaxFadeMs);
            defaults.MaxQueueDelaySeconds = Math.Clamp(defaults.MaxQueueDelaySeconds, 0, 3600);
        }

        private static string AnchorName(CueAnchor anchor) => anchor switch
        {
            CueAnchor.Start => "start",
            CueAnchor.End => "end",
            CueAnchor.Percent => "length to take a percentage of",
            _ => anchor.ToString()
        };

        private static void CheckRange(List<string> problems, string name, int? value, int min, int max)
        {
            if (value is { } v && (v < min || v > max))
                problems.Add($"The {name} must be between {min} and {max}.");
        }

        private static bool FileExists(AudioCuePaths paths, string file)
        {
            try
            {
                return File.Exists(paths.Resolve(file));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException)
            {
                return false;
            }
        }
    }
}

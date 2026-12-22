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
        /// <summary>The longest a clip may be told to wait for others, in seconds.</summary>
        public const int MaxQueueDelaySeconds = 3600;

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

            foreach (var setting in SoundSetting.All)
            {
                if (setting.Get(entry) is { } value && (value < 0 || value > setting.Max))
                    problems.Add($"The {setting.Name} must be between 0 and {setting.Max}.");
            }

            return problems;
        }

        /// <summary>Clamps the defaults to their ranges (they have no "problems": a wrong value just becomes the nearest right one).</summary>
        public static void Normalize(AudioCueDefaults defaults)
        {
            foreach (var setting in SoundSetting.All)
                setting.SetDefault(defaults, Math.Clamp(setting.GetDefault(defaults), 0, setting.Max));
            defaults.MaxQueueDelaySeconds = Math.Clamp(defaults.MaxQueueDelaySeconds, 0, MaxQueueDelaySeconds);
        }

        private static string AnchorName(CueAnchor anchor) => anchor switch
        {
            CueAnchor.Start => "start",
            CueAnchor.End => "end",
            CueAnchor.Percent => "length to take a percentage of",
            _ => anchor.ToString()
        };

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

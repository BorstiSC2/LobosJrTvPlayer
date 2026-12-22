using System.Collections.Generic;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// Which cues of the file may play: the switched-on ones without problems, each with its own key. A cue with problems (or
    /// a missing audio file) is left out and logged.
    /// </summary>
    internal static class ActiveCueList
    {
        public static IReadOnlyList<ActiveCue> From(ILog log, IReadOnlyList<AudioCueEntry> entries, AudioCuePaths paths)
        {
            var active = new List<ActiveCue>();
            var keys = new HashSet<string>();
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (!entry.Enabled)
                    continue;

                var problems = AudioCueValidator.Validate(entry, paths);
                if (problems.Count > 0)
                {
                    var label = string.IsNullOrWhiteSpace(entry.Name) ? $"Cue {i + 1}" : $"Cue \"{entry.Name}\"";
                    log.Log($"{label} is not played: {string.Join(" ", problems)}");
                    continue;
                }

                CueOffset.TryParse(entry.Offset, out var offset);
                active.Add(new ActiveCue(entry, UniqueKey(entry, i, keys), i, offset, paths.Resolve(entry.File)));
            }

            return active;
        }

        /// <summary>The entry's ID; its place in the file if it has none or was copied by hand with its ID (both play then).</summary>
        private static string UniqueKey(AudioCueEntry entry, int index, HashSet<string> used)
        {
            var key = string.IsNullOrWhiteSpace(entry.Id) ? $"#{index + 1}" : entry.Id;
            if (!used.Add(key))
            {
                key = $"{key}#{index + 1}";
                used.Add(key);
            }

            return key;
        }
    }
}

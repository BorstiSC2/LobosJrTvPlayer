using System;
using System.Collections.Generic;
using System.IO;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>A cue that may play: enabled, valid, its file there; offset and path already worked out.</summary>
    /// <param name="Key">The entry's <see cref="AudioCueEntry.Id"/> (its position in the file without one): what "played once" is kept by.</param>
    /// <param name="Index">Its position in the file, the tie-break after <see cref="AudioCueEntry.Order"/>.</param>
    /// <param name="Offset">The parsed <see cref="AudioCueEntry.Offset"/>.</param>
    /// <param name="FullPath">The resolved audio file.</param>
    public sealed record ActiveCue(AudioCueEntry Entry, string Key, int Index, TimeSpan Offset, string FullPath)
    {
        /// <summary>For the log: the entry's name, else its file name.</summary>
        public string Name => string.IsNullOrWhiteSpace(Entry.Name) ? Path.GetFileName(FullPath) : Entry.Name;
    }

    /// <summary>The audio cues as they are now (implemented by <see cref="AudioCueConfigWatcher"/>, which follows the file).</summary>
    public interface ICueConfig
    {
        AudioCueDefaults Defaults { get; }

        /// <summary>The cues that may play (none while the master switch is off).</summary>
        IReadOnlyList<ActiveCue> Cues { get; }

        /// <summary>The file was changed and read again. Raised on the UI thread.</summary>
        event EventHandler? Changed;
    }
}

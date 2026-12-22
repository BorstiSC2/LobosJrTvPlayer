using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>The audio files offered in the file dialog and accepted when dropped.</summary>
    public static class AudioFileTypes
    {
        public static IReadOnlyList<string> Extensions { get; } = new[] { ".mp3", ".wav", ".ogg", ".m4a", ".flac", ".aac", ".opus" };

        public static bool IsAudioFile(string path) =>
            Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }
}

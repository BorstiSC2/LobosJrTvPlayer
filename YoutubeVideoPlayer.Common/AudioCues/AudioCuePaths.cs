using System;
using System.IO;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>Where the audio cue files are: <c>audiocues.json</c> and the <c>AudioCues</c> folder, both in the app folder.</summary>
    public sealed class AudioCuePaths
    {
        public const string ConfigFileName = "audiocues.json";

        public const string FolderName = "AudioCues";

        /// <param name="appFolder">The folder of the player (the editor sits next to it); the running exe's folder by default.</param>
        /// <param name="configFile">The settings file; <see cref="ConfigFileName"/> in <paramref name="appFolder"/> by default.</param>
        public AudioCuePaths(string? appFolder = null, string? configFile = null)
        {
            AppFolder = Path.GetFullPath(appFolder ?? AppContext.BaseDirectory);
            ConfigFile = Path.GetFullPath(configFile ?? Path.Combine(AppFolder, ConfigFileName));
        }

        public string AppFolder { get; }

        public string ConfigFile { get; }

        /// <summary>Where the editor copies the clips.</summary>
        public string CueFolder => Path.Combine(AppFolder, FolderName);

        /// <summary>The full path of a stored file name (relative to the app folder, or absolute).</summary>
        public string Resolve(string file)
        {
            var normalized = (file ?? string.Empty).Trim().Replace('/', Path.DirectorySeparatorChar);
            return Path.GetFullPath(Path.IsPathRooted(normalized) ? normalized : Path.Combine(AppFolder, normalized));
        }

        /// <summary>How a full path is stored: relative with forward slashes inside the app folder (<c>AudioCues/a.mp3</c>), else as it is.</summary>
        public string ToStored(string fullPath)
        {
            var full = Path.GetFullPath(fullPath);
            var relative = Path.GetRelativePath(AppFolder, full);
            return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
                ? full
                : relative.Replace(Path.DirectorySeparatorChar, '/');
        }

        /// <summary>Whether a full path lies in <see cref="CueFolder"/> (or below it).</summary>
        public bool IsInCueFolder(string fullPath)
        {
            var relative = Path.GetRelativePath(CueFolder, Path.GetFullPath(fullPath));
            return !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
        }
    }
}

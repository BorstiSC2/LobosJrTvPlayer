using System;
using System.IO;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>Brings audio files into the app's <c>AudioCues</c> folder.</summary>
    public interface IAudioFileImporter
    {
        /// <summary>
        /// Copies a file into the folder and returns how it is stored in the settings (<c>AudioCues/fanfare.mp3</c>). Throws
        /// if it cannot be copied.
        /// </summary>
        string Import(string sourcePath);
    }

    /// <summary>
    /// Copies files next to the player, so the settings only name files the app owns. A file that is in the folder already
    /// (itself, or one with the same name and content) is used as it is; another file with the same name gets a number
    /// (<c>fanfare (2).mp3</c>), so no clip is ever overwritten.
    /// </summary>
    public sealed class AudioFileImporter : IAudioFileImporter
    {
        private readonly AudioCuePaths _paths;

        public AudioFileImporter(AudioCuePaths paths)
        {
            _paths = paths;
        }

        public string Import(string sourcePath)
        {
            var source = Path.GetFullPath(sourcePath);
            if (_paths.IsInCueFolder(source))
                return _paths.ToStored(source);

            Directory.CreateDirectory(_paths.CueFolder);
            var name = Path.GetFileNameWithoutExtension(source);
            var extension = Path.GetExtension(source);
            for (var number = 1; ; number++)
            {
                var target = Path.Combine(_paths.CueFolder, number == 1 ? name + extension : $"{name} ({number}){extension}");
                if (File.Exists(target))
                {
                    if (SameContent(source, target))
                        return _paths.ToStored(target);
                    continue;
                }

                File.Copy(source, target);
                return _paths.ToStored(target);
            }
        }

        private static bool SameContent(string first, string second)
        {
            using var a = File.OpenRead(first);
            using var b = File.OpenRead(second);
            if (a.Length != b.Length)
                return false;

            var bufferA = new byte[81920];
            var bufferB = new byte[81920];
            while (true)
            {
                var read = a.ReadAtLeast(bufferA, bufferA.Length, throwOnEndOfStream: false);
                b.ReadAtLeast(bufferB, bufferB.Length, throwOnEndOfStream: false);
                if (!bufferA.AsSpan(0, read).SequenceEqual(bufferB.AsSpan(0, read)))
                    return false;
                if (read < bufferA.Length)
                    return true;
            }
        }
    }
}

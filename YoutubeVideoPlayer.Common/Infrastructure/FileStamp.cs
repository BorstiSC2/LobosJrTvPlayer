using System;
using System.IO;

namespace YouTubeVideoPlayer.Infrastructure
{
    /// <summary>A file's time and size: two different stamps of a file mean that it was changed in between.</summary>
    /// <param name="Exists"><c>false</c> (with the other values empty) if there is no such file.</param>
    public readonly record struct FileStamp(bool Exists, DateTime Written, long Length)
    {
        /// <summary>The file as it is now; <c>null</c> if that cannot be told at the moment (no access, a drive that is gone).</summary>
        public static FileStamp? Of(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists ? new FileStamp(true, file.LastWriteTimeUtc, file.Length) : default(FileStamp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}

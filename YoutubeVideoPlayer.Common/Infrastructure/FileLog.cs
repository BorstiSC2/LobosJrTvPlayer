using System;
using System.IO;
using System.Security;

namespace YouTubeVideoPlayer.Infrastructure
{
    /// <summary>
    /// Writes <c>errorlog.txt</c>. A log must never be the reason for a failure: it is called from <c>catch</c> blocks
    /// and <c>async void</c> handlers, where an exception would take the application down. So a log file that cannot be
    /// written (held by another instance on a shared folder, a sync client or a virus scanner; no access) is skipped.
    /// Writes stop once the file reaches <see cref="MaxSizeBytes"/>.
    /// </summary>
    public sealed class FileLog : ILog
    {
        /// <summary>The file name next to the executable.</summary>
        public const string FileName = "errorlog.txt";

        /// <summary>Nothing more is written once the file is this large.</summary>
        public const long MaxSizeBytes = 5 * 1024 * 1024; // 5 MB

        private readonly object _lock = new();
        private readonly TimeProvider _time;

        /// <param name="path">The log file; <see cref="FileName"/> next to the executable by default.</param>
        /// <param name="time">The clock for the time stamps; <see cref="TimeProvider.System"/> by default.</param>
        public FileLog(string? path = null, TimeProvider? time = null)
        {
            Path = path ?? System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);
            _time = time ?? TimeProvider.System;
        }

        /// <summary>Where the log is written.</summary>
        public string Path { get; }

        /// <summary>Empties the log (at the start of the app). If that is not possible, new entries are appended.</summary>
        public void Clear()
        {
            lock (_lock)
            {
                try
                {
                    if (File.Exists(Path))
                        File.WriteAllText(Path, string.Empty);
                }
                catch (Exception ex) when (IsFileError(ex))
                {
                    // The old log stays; new entries are appended to it.
                }
            }
        }

        public void Log(string message, Exception? exception)
        {
            if (exception == null || IsTooLarge())
                return;

            var entry =
                $"[{Now}] {exception.GetType().FullName}{Environment.NewLine}" +
                $"Message: {message} - {exception.Message}{Environment.NewLine}" +
                $"StackTrace:{Environment.NewLine}{exception.StackTrace}{Environment.NewLine}";

            if (exception.InnerException != null)
            {
                entry +=
                    $"Inner Exception:{Environment.NewLine}" +
                    $"{exception.InnerException}{Environment.NewLine}";
            }

            Append(entry + new string('-', 80) + Environment.NewLine);
        }

        public void Log(string message)
        {
            if (string.IsNullOrWhiteSpace(message) || IsTooLarge())
                return;

            Append($"[{Now}] {message}{Environment.NewLine}" + new string('-', 80) + Environment.NewLine);
        }

        private string Now => _time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss");

        private bool IsTooLarge()
        {
            try
            {
                return File.Exists(Path) && new FileInfo(Path).Length >= MaxSizeBytes;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                return false; // the append decides whether the file can be written at all
            }
        }

        private void Append(string entry)
        {
            lock (_lock)
            {
                try
                {
                    File.AppendAllText(Path, entry);
                }
                catch (Exception ex) when (IsFileError(ex))
                {
                    // Nothing sensible is left to do with a message that cannot be logged.
                }
            }
        }

        private static bool IsFileError(Exception ex) =>
            ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException;
    }
}

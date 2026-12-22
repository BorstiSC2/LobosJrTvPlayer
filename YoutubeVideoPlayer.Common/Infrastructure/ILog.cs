using System;

namespace YouTubeVideoPlayer.Infrastructure
{
    /// <summary>
    /// Where the app writes what happened (<see cref="FileLog"/>: <c>errorlog.txt</c>). Every class that logs gets one
    /// through its constructor. A log must never be the reason for a failure: it is called from <c>catch</c> blocks and
    /// <c>async void</c> handlers, so an implementation never throws.
    /// </summary>
    public interface ILog
    {
        /// <summary>Logs a line; a blank message is ignored.</summary>
        void Log(string message);

        /// <summary>Logs a failure with its exception; nothing is written without one (<paramref name="exception"/> is <c>null</c>).</summary>
        void Log(string message, Exception? exception);
    }

    /// <summary>A log that writes nothing (tools and tests that do not look at the log).</summary>
    public sealed class NullLog : ILog
    {
        public static readonly NullLog Instance = new();

        private NullLog()
        {
        }

        public void Log(string message)
        {
        }

        public void Log(string message, Exception? exception)
        {
        }
    }
}

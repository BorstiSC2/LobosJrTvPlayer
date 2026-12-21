using System;

namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// How long to wait before the next attempt to connect to the Twitch chat: <see cref="InitialDelay"/> after the first
    /// failure, doubling with every further one up to <see cref="MaxDelay"/>, and back to the start once the bot is
    /// connected (<see cref="Reset"/>).
    /// </summary>
    internal sealed class ReconnectBackoff
    {
        /// <summary>Wait before the first new attempt after a connect failed; it doubles with every further failure.</summary>
        public static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(15);

        /// <summary>The longest wait between two connect attempts.</summary>
        public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(5);

        /// <summary>The doublings that are computed at most (far beyond <see cref="MaxDelay"/>), so the number cannot overflow.</summary>
        private const int MaxDoublings = 10;

        private int _failures;

        /// <summary>The failed attempts since the start or the last <see cref="Reset"/>.</summary>
        public int Failures => _failures;

        /// <summary>Counts a failed attempt and returns how long to wait before the next one.</summary>
        public TimeSpan NextDelay()
        {
            var delay = InitialDelay * Math.Pow(2, Math.Min(_failures, MaxDoublings));
            if (delay > MaxDelay)
                delay = MaxDelay;

            _failures++;
            return delay;
        }

        /// <summary>The bot is connected: the next failure waits <see cref="InitialDelay"/> again.</summary>
        public void Reset() => _failures = 0;
    }
}

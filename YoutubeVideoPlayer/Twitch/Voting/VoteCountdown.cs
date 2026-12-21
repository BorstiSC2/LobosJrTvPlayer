using System;
using System.Threading;
using System.Threading.Tasks;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>The countdown every chat vote runs: a warning halfway through longer votes, the time left, how it ends.</summary>
    public static class VoteCountdown
    {
        /// <summary>Votes of at least this length get a warning halfway through ("1 minute left! ...").</summary>
        public static readonly TimeSpan WarningFrom = TimeSpan.FromSeconds(60);

        /// <summary>
        /// Whether a vote is in its last part (<see cref="VoteDisplay.Ending"/>): once its warning has been posted, or, for a
        /// vote too short for one, from halfway on.
        /// </summary>
        public static bool IsEnding(bool warned, TimeSpan duration, TimeSpan? left) =>
            warned || (duration < WarningFrom && left is { } remaining && remaining <= duration / 2);

        /// <summary>The time left until <paramref name="endsAt"/> on <paramref name="time"/>; never negative.</summary>
        public static TimeSpan TimeLeft(DateTimeOffset endsAt, TimeProvider time)
        {
            var left = endsAt - time.GetUtcNow();
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }

        /// <summary>
        /// Waits <paramref name="duration"/> on <paramref name="time"/>. A vote of <see cref="WarningFrom"/> or longer calls
        /// <paramref name="warn"/> halfway, with the time that is left then, and the rest of the countdown waits for it.
        /// </summary>
        /// <exception cref="OperationCanceledException">The vote was cancelled.</exception>
        public static async Task RunAsync(
            TimeSpan duration, TimeProvider time, Func<TimeSpan, Task> warn, CancellationToken cancellationToken)
        {
            var warnAt = duration >= WarningFrom ? duration / 2 : TimeSpan.Zero;
            if (warnAt > TimeSpan.Zero)
            {
                await Task.Delay(warnAt, time, cancellationToken);
                await warn(duration - warnAt);
            }

            await Task.Delay(duration - warnAt, time, cancellationToken);
        }

        /// <summary>
        /// Runs a vote: a cancellation ends it quietly; any other failure also ends its session (<paramref name="endSession"/>:
        /// a session left behind would block every later vote) and is passed on.
        /// </summary>
        public static async Task GuardAsync(Func<Task> run, Action endSession)
        {
            try
            {
                await run();
            }
            catch (OperationCanceledException)
            {
                // The vote was cancelled (by a moderator, a video change, or the app closing).
            }
            catch
            {
                endSession();
                throw;
            }
        }
    }
}

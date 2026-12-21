using System;
using System.Threading;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Playback
{
    /// <summary>
    /// Runs one playback operation at a time (play the next video, play a requested one, resume): a new operation first
    /// cancels the one that is registered and waits for it to end, so overlapping triggers (a skip during a vote winner's
    /// lookup, the end of a video during a resume) cannot both drive the player.
    /// </summary>
    /// <remarks>
    /// Must be used on the UI thread, like its owner: the check for a registered operation and the registration of the
    /// new one happen without an <c>await</c> in between, which is what keeps two callers from both starting one.
    /// The log lines name <c>PlayNextAsync</c> for every kind of operation, as they always have.
    /// </remarks>
    internal sealed class SerializedOperationRunner
    {
        private readonly ILog _log;

        public SerializedOperationRunner(ILog log) => _log = log;

        private CancellationTokenSource? _cancellationTokenSource;
        private Task? _task;
        private bool _cancelled;

        /// <summary>
        /// Whether an operation is registered, i.e. the next <see cref="RunAsync"/> would have to cancel it first. While
        /// it is, the player may be idle by design (a video is being looked up).
        /// </summary>
        public bool IsBusy => _cancellationTokenSource != null;

        /// <summary>
        /// Cancels and awaits whatever is registered, then runs <paramref name="operation"/> with a token that the next
        /// call (or <see cref="Cancel"/>) cancels. Returns the operation's result, or <c>false</c> if it never ran
        /// because <see cref="Cancel"/> was called. A previous operation that failed is only logged: it must not keep
        /// the next one from running.
        /// </summary>
        public async Task<bool> RunAsync(Func<CancellationToken, Task<bool>> operation)
        {
            if (_cancelled)
                return false;

            // Cancel and await whatever is registered. Other callers may register a new operation while
            // we wait, so look again after every await until nothing is left. Between the last check and
            // the registration below there is no await, so two callers can never both start an operation.
            while (_cancellationTokenSource is { } previousCancellationTokenSource)
            {
                var previousTask = _task;

                _log.Log("Cancelling previous PlayNextAsync operation...");

                await previousCancellationTokenSource.CancelAsync();

                if (previousTask != null)
                {
                    try
                    {
                        await previousTask;
                    }
                    catch (OperationCanceledException)
                    {
                        // Expected when the previous operation was cancelled.
                    }
                    catch (Exception ex)
                    {
                        _log.Log("Previous PlayNextAsync operation failed.", ex);
                    }
                }

                // Only clear the fields if they still refer to the operation that we captured.
                if (ReferenceEquals(_cancellationTokenSource, previousCancellationTokenSource))
                {
                    _cancellationTokenSource = null;
                    _task = null;
                }

                previousCancellationTokenSource.Dispose();
            }

            if (_cancelled)
                return false;

            var cancellationTokenSource = new CancellationTokenSource();
            _cancellationTokenSource = cancellationTokenSource;

            var currentTask = operation(cancellationTokenSource.Token);
            _task = currentTask;

            try
            {
                return await currentTask;
            }
            finally
            {
                // Only clean up if this is still the current operation.
                if (ReferenceEquals(_task, currentTask))
                    _task = null;

                if (ReferenceEquals(_cancellationTokenSource, cancellationTokenSource))
                {
                    _cancellationTokenSource = null;
                    cancellationTokenSource.Dispose();
                }
            }
        }

        /// <summary>Cancels the registered operation and refuses new ones, because the owner is being disposed.</summary>
        public void Cancel()
        {
            _cancelled = true;
            _cancellationTokenSource?.Cancel();
        }
    }
}

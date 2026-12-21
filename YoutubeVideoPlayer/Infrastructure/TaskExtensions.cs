using System;
using System.Threading.Tasks;

namespace YouTubeVideoPlayer.Infrastructure
{
    public static class TaskExtensions
    {
        /// <summary>
        /// Runs a task without awaiting it, logging any exception instead of losing it.
        /// </summary>
        /// <param name="log">Where a failure is logged.</param>
        public static async void FireAndForget(this Task task, ILog log, string context)
        {
            try
            {
                await task;
            }
            catch (OperationCanceledException)
            {
                // Cancellation is an expected way for background work to end.
            }
            catch (Exception ex)
            {
                log.Log(context, ex);
            }
        }
    }
}

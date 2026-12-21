using System;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Twitch
{
    public static class ChatChannelExtensions
    {
        /// <summary>
        /// Sends a chat message; a failure is only logged (with <paramref name="failureLog"/>), so a failing chat never
        /// stops what sends it (a vote, the playback of its winner).
        /// </summary>
        public static async Task TrySendAsync(this IChatChannel chat, ILog log, string message, string failureLog)
        {
            try
            {
                await chat.SendMessageAsync(message);
            }
            catch (Exception ex)
            {
                log.Log(failureLog, ex);
            }
        }
    }
}

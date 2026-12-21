namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// Decides what the bot says in chat when its connection changes: a greeting the first time it is connected, a
    /// "back online" after a lost connection came back, nothing after a planned credential swap (a renewed token, every
    /// few hours), and a goodbye when the app closes while connected.
    /// </summary>
    internal sealed class ConnectionAnnouncer
    {
        /// <summary>Posted in chat when the bot connects for the first time after the app started.</summary>
        public const string ConnectedMessage = "Vod-Bot online. Have fun watching!";

        /// <summary>
        /// Posted in chat when the bot is back after the connection was lost (not for a credential swap
        /// after a token renewal).
        /// </summary>
        public const string ReconnectedMessage = "Vod-Bot lost its connection and is back online.";

        /// <summary>Posted in chat when the application closes while the bot is connected.</summary>
        public const string GoodbyeMessage = "Vod-Bot is going offline. See you next time!";

        private bool _quietReconnect;
        private bool _hasConnected;

        /// <summary>
        /// The connection is about to be closed for a planned credential swap: the next change to connected is not
        /// announced (the chat should not see a new greeting every few hours).
        /// </summary>
        public void ExpectQuietReconnect() => _quietReconnect = true;

        /// <summary>The attempt that a quiet reconnect was expected for failed: a later connection is announced again.</summary>
        public void CancelQuietReconnect() => _quietReconnect = false;

        /// <summary>
        /// The bot is connected (joined, or reconnected by TwitchLib). Returns the message to post, or <c>null</c> for
        /// the reconnect of a credential swap.
        /// </summary>
        public string? OnConnected()
        {
            var quiet = _quietReconnect;
            var initial = !_hasConnected;
            _quietReconnect = false;
            _hasConnected = true;

            if (quiet)
                return null;

            return initial ? ConnectedMessage : ReconnectedMessage;
        }

        /// <summary>The message to post when the app closes in the given state, or <c>null</c> if nothing can be sent.</summary>
        public string? Goodbye(TwitchConnectionState state) =>
            state == TwitchConnectionState.Connected ? GoodbyeMessage : null;
    }
}

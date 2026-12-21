namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// A viewer as the votes and the chatter count see them, independent of how the chat delivered the message: a key that
    /// tells viewers apart (one ballot each), and the names for the log and the chat.
    /// </summary>
    /// <param name="Key">The numeric Twitch user ID, or the login name if there is none.</param>
    /// <param name="Login">The login name (lower case), for the log.</param>
    /// <param name="DisplayName">The name as the chat shows it, for replies.</param>
    public sealed record ChatUser(string Key, string Login, string DisplayName)
    {
        /// <summary>The sender of a chat command.</summary>
        public static ChatUser From(ChatCommandContext context) =>
            new(KeyOf(context.UserId, context.Username), context.Username, context.DisplayName);

        /// <summary>The key of a viewer: the user ID, or the login name if there is none.</summary>
        public static string KeyOf(string? userId, string login) => string.IsNullOrEmpty(userId) ? login : userId;
    }
}

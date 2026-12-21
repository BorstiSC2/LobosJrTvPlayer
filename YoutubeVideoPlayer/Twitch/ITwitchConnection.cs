using System;
using System.Threading.Tasks;

namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// The bot's connection to the chat as the window shows it, and starting it (implemented by
    /// <see cref="TwitchChatService"/>, next to <see cref="IChatChannel"/> for the chat itself).
    /// </summary>
    public interface ITwitchConnection
    {
        /// <summary>The VOD channel: the only chat the bot joins, reads and posts in.</summary>
        string VodChannel { get; }

        /// <summary><c>true</c> if the bot signs in through the app (and can be signed in again from the UI).</summary>
        bool UsesAppSignIn { get; }

        /// <summary>The account the bot is connected with.</summary>
        string BotLogin { get; }

        TwitchConnectionState State { get; }

        event EventHandler<TwitchConnectionState>? StateChanged;

        /// <summary>Signs in (if needed) and connects.</summary>
        Task StartAsync();
    }
}

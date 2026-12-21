using System;
using System.Threading;
using System.Threading.Tasks;

namespace YouTubeVideoPlayer.Twitch.Auth
{
    /// <summary>
    /// The bot's token from the app sign-in, kept valid (implemented by <see cref="TwitchTokenManager"/>): what the chat
    /// connection and the Twitch API client need.
    /// </summary>
    public interface ITwitchTokenSource : ITokenLifetime
    {
        /// <summary>The current token, or <c>null</c> if the bot is not signed in.</summary>
        TwitchToken? Current { get; }

        /// <summary>A new token is available (after sign-in or refresh); reconnect with it.</summary>
        event EventHandler<TwitchToken>? TokenChanged;

        /// <summary>Twitch rejected the stored token; the user has to sign in again.</summary>
        event EventHandler? SignInRequired;

        /// <summary>Loads the stored token and makes sure it is valid; <c>null</c> if a sign-in is needed.</summary>
        Task<TwitchToken?> InitializeAsync();

        /// <summary>Refreshes the token now; <c>false</c> if no valid token is available afterwards.</summary>
        Task<bool> RefreshAsync();
    }

    /// <summary>Signing the bot in with the device code flow (the sign-in dialog).</summary>
    public interface IDeviceCodeSignIn
    {
        /// <summary>
        /// Signs the bot in. <paramref name="showCode"/> is called with the code the user has to confirm on twitch.tv; the
        /// method returns once the user confirmed.
        /// </summary>
        Task<TwitchToken> SignInWithDeviceCodeAsync(Action<DeviceCodeInfo> showCode, CancellationToken cancellationToken);
    }
}

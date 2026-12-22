namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// A command everybody may use, with arguments that only moderators, the broadcaster and the privileged users may add
    /// (<c>!shuffle</c> tells the state, <c>!shuffle on</c> changes it). <see cref="ChatCommandManager"/> checks the
    /// permission, like that of a command that is for moderators only.
    /// </summary>
    public interface IModeratorOption
    {
        /// <summary>The arguments as <c>!modvodcommands</c> lists them, e.g. <c>on/off</c>.</summary>
        string Usage { get; }

        /// <summary>Whether this message uses the part for moderators.</summary>
        bool IsUsedIn(ChatCommandContext context);
    }
}

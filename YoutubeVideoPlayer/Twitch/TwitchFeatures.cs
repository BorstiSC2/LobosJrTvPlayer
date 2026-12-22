using System;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Twitch.Auth;
using YouTubeVideoPlayer.Twitch.Commands;
using YouTubeVideoPlayer.Twitch.Voting;
using YouTubeVideoPlayer.YouTube;

namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// Everything the Twitch bot brings, built from <c>twitchsettings.json</c> and wired to the player: the chat, the
    /// sign-in, the votes, the announcements, the main-channel watch and the chat commands. Disposing it shuts them down
    /// in the right order, the chat last (it says goodbye).
    /// </summary>
    /// <remarks>Part of the composition root: <see cref="Program"/> creates it on the UI thread.</remarks>
    public sealed class TwitchFeatures : IDisposable
    {
        /// <summary>How long closing the app waits for the bot to say goodbye and disconnect.</summary>
        public static readonly TimeSpan DisconnectTimeLimit = TimeSpan.FromSeconds(3);

        private readonly ChatActivityTracker _chatters;
        private readonly PlaylistAnnouncer _announcer;
        private readonly TwitchStreamClient? _streams;
        private readonly MainChannelWatcher? _mainChannel;
        private readonly ChatCommandManager _commands;
        private bool _disposed;

        private TwitchFeatures(
            ILog log,
            TwitchSettings settings,
            IPlayback playback,
            IPlaylistManager playlists,
            IYouTubeService youtube,
            Action showNowPlaying)
        {
            BotLogin = settings.SignIn.BotLogin;
            Tokens = settings.UsesAppSignIn
                ? new TwitchTokenManager(log, new TwitchAuthClient(settings.SignIn.ClientId), new TwitchTokenStore(log))
                : null;
            Chat = new TwitchChatService(log, settings, Tokens);

            Votes = new SkipVoteManager(
                log,
                Chat,
                playback,
                playlists,
                youtube,
                TimeSpan.FromSeconds(settings.ForceVoteSkip.DurationSeconds),
                SkipVoteManager.OptionCount)
            {
                RevoteDuration = TimeSpan.FromSeconds(settings.Revote.DurationSeconds)
            };
            _chatters = new ChatActivityTracker(
                Chat,
                TimeSpan.FromMinutes(settings.ChatterAverage.WindowMinutes),
                TimeSpan.FromMinutes(settings.ChatterAverage.BucketMinutes));
            VoteSkip = new VoteSkipManager(
                log,
                Chat,
                playback,
                Votes,
                () => _chatters.AverageUniqueChatters,
                TimeSpan.FromSeconds(settings.VoteSkip.DurationSeconds),
                TimeSpan.FromMinutes(settings.VoteSkip.CooldownMinutes),
                new ViewerCooldown(TimeSpan.FromMinutes(settings.VoteSkip.UserCooldownMinutes)),
                new VoteSkipQuorum(settings.VoteSkip.RequiredPercent))
            {
                NextVideoVoteDuration = TimeSpan.FromSeconds(settings.VoteSkip.NextVideoVoteDurationSeconds)
            };
            VoteRegistry = new VoteRegistry(Votes, VoteSkip);
            AutoVote = new AutoVoteManager(
                log,
                Chat,
                playback,
                Votes,
                leadTime: TimeSpan.FromSeconds(settings.AutoVote.LeadTimeSeconds),
                isOtherVoteRunning: () => VoteSkip.IsRunning,
                voteDuration: TimeSpan.FromSeconds(settings.AutoVote.DurationSeconds));
            _announcer = new PlaylistAnnouncer(log, Chat, playlists, playback);

            // The main channel is only watched through the Twitch API; the bot stays in the VOD chat.
            if (settings.MainChannel.Length > 0)
            {
                _streams = new TwitchStreamClient(TwitchStreamClient.CredentialsFor(settings, Tokens));
                _mainChannel = new MainChannelWatcher(log, Chat, _streams, settings.MainChannel);
                _mainChannel.Start();
            }

            _commands = new ChatCommandManager(
                log,
                Chat,
                ChatCommandCatalog.Create(log, settings.CommandCooldownSeconds, playback, playlists, AutoVote, Tokens,
                    Votes, VoteSkip, VoteRegistry, showNowPlaying, () => _commands!.Commands),
                settings.PrivilegedUsers);
        }

        /// <summary>The bot's chat in the VOD channel.</summary>
        public TwitchChatService Chat { get; }

        /// <summary>The app's sign-in; <c>null</c> with a token from the settings.</summary>
        public TwitchTokenManager? Tokens { get; }

        /// <summary>The bot login the settings expect (may be empty).</summary>
        public string BotLogin { get; }

        public SkipVoteManager Votes { get; }

        public VoteSkipManager VoteSkip { get; }

        public AutoVoteManager AutoVote { get; }

        public VoteRegistry VoteRegistry { get; }

        /// <summary>The watch of the main channel; <c>null</c> without <c>mainChannel</c> in the settings.</summary>
        public ILiveAlerts? MainChannel => _mainChannel;

        /// <summary>
        /// The bot as <paramref name="settings"/> describes it; <c>null</c> if the settings are missing or incomplete (the bot
        /// is off).
        /// </summary>
        /// <param name="showNowPlaying">Brings the "now playing" card up (<c>!current</c>).</param>
        public static TwitchFeatures? Create(
            ILog log, TwitchSettings? settings, IPlayback playback, IPlaylistManager playlists, IYouTubeService youtube, Action showNowPlaying) =>
            settings is { IsComplete: true } ? new TwitchFeatures(log, settings, playback, playlists, youtube, showNowPlaying) : null;

        /// <summary>
        /// Stops the votes, the announcements and the commands, then disconnects the chat (on the thread pool, because the
        /// message loop has ended, and for at most <see cref="DisconnectTimeLimit"/>), then the sign-in.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            AutoVote.Dispose();
            _announcer.Dispose();
            _mainChannel?.Dispose();
            _streams?.Dispose();
            _commands.Dispose();
            VoteSkip.Dispose();
            _chatters.Dispose();
            Votes.Dispose();
            Task.Run(() => Chat.DisposeAsync().AsTask()).Wait(DisconnectTimeLimit);
            Tokens?.Dispose();
        }
    }
}

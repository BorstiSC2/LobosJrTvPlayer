using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// Bot credentials and options, read from <c>twitchsettings.json</c> next to the executable
    /// (<see cref="TwitchSettingsFile"/> reads, migrates and writes the file). This class holds the settings, their
    /// defaults and their ranges (<see cref="Normalize"/>).
    /// </summary>
    public sealed class TwitchSettings
    {
        public const string FileName = "twitchsettings.json";

        /// <summary>
        /// The shortest length of any vote, in seconds: the lower bound of every vote length setting, and of a vote that is
        /// shortened to end in time (<see cref="Voting.SkipVoteManager.MinimumDuration"/>).
        /// </summary>
        public const int MinVoteSeconds = 15;

        /// <summary>The layout of the file (<see cref="TwitchSettingsMigration.CurrentVersion"/> once loaded).</summary>
        public int Version { get; set; } = TwitchSettingsMigration.CurrentVersion;

        public bool Enabled { get; set; } = true;

        /// <summary>
        /// The channel the bot lives in (the VOD channel), without the leading <c>#</c>: the only chat it joins, reads and
        /// posts in.
        /// </summary>
        public string VodChannel { get; set; } = string.Empty;

        /// <summary>
        /// The streamer's main channel, without the leading <c>#</c>. The bot never joins it; it only checks through the
        /// Twitch API whether it went live, and then says so in the VOD chat (<see cref="MainChannelWatcher"/>). Empty: no
        /// check.
        /// </summary>
        public string MainChannel { get; set; } = string.Empty;

        /// <summary>How the bot signs in.</summary>
        public SignInSettings SignIn { get; set; } = new();

        /// <summary>
        /// Login names or numeric user IDs that may use moderator-only commands even without being
        /// a moderator, e.g. your own account for testing.
        /// </summary>
        public List<string> PrivilegedUsers { get; set; } = new();

        /// <summary>The minimum time between two uses of each command, to stay below Twitch's rate limits.</summary>
        public CommandCooldownSettings CommandCooldownSeconds { get; set; } = new();

        /// <summary>The vote about the next video that a moderator starts with <c>!forcevoteskip</c>.</summary>
        public ForceVoteSkipSettings ForceVoteSkip { get; set; } = new();

        /// <summary>The vote about the video after the current one, shortly before it ends (the "Autovote" option).</summary>
        public AutoVoteSettings AutoVote { get; set; } = new();

        /// <summary>The viewers' vote to skip the current video (<c>!voteskip</c>, ballots <c>!skip</c> / <c>!stay</c>).</summary>
        public VoteSkipSettings VoteSkip { get; set; } = new();

        /// <summary>The vote that repeats any of these votes when its winner could not be played.</summary>
        public RevoteSettings Revote { get; set; } = new();

        /// <summary>The rolling average of unique chatters that <c>!voteskip</c> measures against.</summary>
        public ChatterAverageSettings ChatterAverage { get; set; } = new();

        /// <summary>The bot signs in through the app (device code flow) and renews its token automatically.</summary>
        [JsonIgnore]
        public bool UsesAppSignIn => !string.IsNullOrWhiteSpace(SignIn.ClientId);

        [JsonIgnore]
        public bool IsComplete =>
            Enabled
            && !string.IsNullOrWhiteSpace(VodChannel)
            && (UsesAppSignIn
                || (!string.IsNullOrWhiteSpace(SignIn.BotLogin) && !string.IsNullOrWhiteSpace(SignIn.OAuthToken)));

        public sealed class SignInSettings
        {
            /// <summary>
            /// Client ID of the application registered in the Twitch developer console (client type "Public").
            /// If set, the bot signs in through the app and its token is renewed automatically.
            /// </summary>
            public string ClientId { get; set; } = string.Empty;

            /// <summary>
            /// Login name of the bot account. Required for a manual <see cref="OAuthToken"/>; with
            /// <see cref="ClientId"/> it is optional and only used to warn about signing in with another account.
            /// </summary>
            public string BotLogin { get; set; } = string.Empty;

            /// <summary>
            /// Manually created chat token (scopes <c>chat:read</c>, <c>chat:edit</c>). Only used when no
            /// <see cref="ClientId"/> is set; it is not renewed automatically.
            /// </summary>
            [JsonProperty("oauthToken")]
            public string OAuthToken { get; set; } = string.Empty;
        }

        /// <summary>
        /// Seconds per command (0 turns a cooldown off). Each command has its own, except the moderator commands that change
        /// what plays, which share one timer: a second one right after the first would stack up (two skips at once).
        /// <c>!forcevoteskip</c>, <c>!cancelvote</c> and the ballots have none (a running vote blocks them anyway).
        /// </summary>
        public sealed class CommandCooldownSettings
        {
            /// <summary><c>!forceskip</c>, <c>!skipplaylist</c>, <c>!reload</c>, <c>!play</c> and <c>!pause</c> together.</summary>
            public int PlaybackControl { get; set; } = 3;

            public int Current { get; set; } = 5;

            public int Playlist { get; set; } = 5;

            /// <summary>Only throttles the replies; the vote has a cooldown of its own (<see cref="VoteSkipSettings.CooldownMinutes"/>).</summary>
            public int VoteSkip { get; set; } = 5;

            /// <summary>At least 30 seconds.</summary>
            public int VoteInfo { get; set; } = 30;

            public int ShuffleStatus { get; set; } = 3;

            public int ToggleShuffle { get; set; } = 3;

            public int PlaylistShuffleStatus { get; set; } = 3;

            public int TogglePlaylistShuffle { get; set; } = 3;

            public int AutoVoteStatus { get; set; } = 5;

            public int ToggleAutoVote { get; set; } = 5;

            public int Token { get; set; } = 5;

            public int VodCommands { get; set; } = 5;

            public int ModVodCommands { get; set; } = 5;

            public int CommandHelp { get; set; } = 5;
        }

        public sealed class ForceVoteSkipSettings
        {
            /// <summary>
            /// How long a vote started with <c>!forcevoteskip</c> runs (15 to 1800), counted from the moment the last option
            /// has been posted.
            /// </summary>
            public int DurationSeconds { get; set; } = 120;
        }

        public sealed class RevoteSettings
        {
            /// <summary>
            /// How long the vote runs that repeats a vote whose winner could not be played (15 to 600), counted from the
            /// moment the last option has been posted. Shorter, because a video the chat did not choose is playing meanwhile.
            /// </summary>
            public int DurationSeconds { get; set; } = 45;
        }

        public sealed class AutoVoteSettings
        {
            /// <summary>How long before the end of a video the Autovote starts its vote about the next one (60 to 3600).</summary>
            public int LeadTimeSeconds { get; set; } = 400;

            /// <summary>
            /// How long the Autovote's vote runs (15 to 1800), counted from the moment the last option has been posted. It
            /// is shortened if the video would end first.
            /// </summary>
            public int DurationSeconds { get; set; } = 300;
        }

        public sealed class VoteSkipSettings
        {
            /// <summary>How long a <c>!voteskip</c> vote runs (15 to 600).</summary>
            public int DurationSeconds { get; set; } = 120;

            /// <summary>
            /// The share of the average unique chatters (in percent, 1 to 100) that has to type <c>!skip</c> for the vote
            /// to succeed (besides more <c>!skip</c> than <c>!stay</c>); at least
            /// <see cref="Voting.VoteSkipQuorum.MinimumVotes"/> votes, whatever the share comes to.
            /// </summary>
            public int RequiredPercent { get; set; } = 65;

            /// <summary>How long nobody can use <c>!voteskip</c> after a vote with a result, skip or stay (1 to 1440).</summary>
            public int CooldownMinutes { get; set; } = 30;

            /// <summary>
            /// How long the viewer who started a vote with a result cannot start another one (0 to 1440; 0 turns it off).
            /// </summary>
            public int UserCooldownMinutes { get; set; } = 60;

            /// <summary>
            /// How long the vote for the next video runs that a won <c>!voteskip</c> starts (15 to 1800), counted from the
            /// moment the last option has been posted.
            /// </summary>
            public int NextVideoVoteDurationSeconds { get; set; } = 120;
        }

        public sealed class ChatterAverageSettings
        {
            /// <summary>How far back the average reaches (5 to 1440).</summary>
            public int WindowMinutes { get; set; } = 60;

            /// <summary>The length of one bucket, in which the different chatters are counted (1 to 60, at most the window).</summary>
            public int BucketMinutes { get; set; } = 5;
        }

        /// <summary>
        /// Loads the settings from <c>twitchsettings.json</c> (see <see cref="TwitchSettingsFile.Load"/>); returns
        /// <c>null</c> if the file is missing, cannot be read or the bot is not set up.
        /// </summary>
        /// <param name="baseDirectory">Folder containing the file; the application folder by default.</param>
        public static TwitchSettings? Load(ILog log, string? baseDirectory = null) => TwitchSettingsFile.Load(log, baseDirectory);

        /// <summary>
        /// Every setting with its default, in the order of the file (the example file has the same): what
        /// <see cref="JsonSettings.AddMissing"/> fills a file up from.
        /// </summary>
        internal static JObject DefaultJson() =>
            JObject.FromObject(new TwitchSettings(), JsonSerializer.Create(new JsonSerializerSettings
            {
                ContractResolver = new CamelCasePropertyNamesContractResolver()
            }));

        /// <summary>A channel name as Twitch uses it: trimmed, without <c>#</c>, in lower case.</summary>
        private static string ChannelName(string? name) => (name ?? string.Empty).Trim().TrimStart('#').ToLowerInvariant();

        /// <summary>Seconds of a command cooldown: 0 (off) to an hour.</summary>
        private static int CooldownSeconds(int value) => Math.Clamp(value, 0, 3600);

        /// <summary>
        /// Trims the names, fills sections that the file set to <c>null</c>, and keeps every number in its range. The one
        /// place where the ranges of the settings are enforced.
        /// </summary>
        internal void Normalize()
        {
            SignIn ??= new();
            CommandCooldownSeconds ??= new();
            ForceVoteSkip ??= new();
            AutoVote ??= new();
            VoteSkip ??= new();
            Revote ??= new();
            ChatterAverage ??= new();

            Version = TwitchSettingsMigration.CurrentVersion;
            VodChannel = ChannelName(VodChannel);
            MainChannel = ChannelName(MainChannel);
            SignIn.BotLogin = (SignIn.BotLogin ?? string.Empty).Trim().ToLowerInvariant();
            SignIn.OAuthToken = (SignIn.OAuthToken ?? string.Empty).Trim();
            SignIn.ClientId = (SignIn.ClientId ?? string.Empty).Trim();
            PrivilegedUsers = (PrivilegedUsers ?? new())
                .Where(u => u != null)
                .Select(u => u.Trim().TrimStart('@').ToLowerInvariant())
                .Where(u => u.Length > 0)
                .ToList();

            var cooldowns = CommandCooldownSeconds;
            cooldowns.PlaybackControl = CooldownSeconds(cooldowns.PlaybackControl);
            cooldowns.Current = CooldownSeconds(cooldowns.Current);
            cooldowns.Playlist = CooldownSeconds(cooldowns.Playlist);
            cooldowns.VoteSkip = CooldownSeconds(cooldowns.VoteSkip);
            cooldowns.VoteInfo = Math.Clamp(cooldowns.VoteInfo, 30, 3600);
            cooldowns.ShuffleStatus = CooldownSeconds(cooldowns.ShuffleStatus);
            cooldowns.ToggleShuffle = CooldownSeconds(cooldowns.ToggleShuffle);
            cooldowns.PlaylistShuffleStatus = CooldownSeconds(cooldowns.PlaylistShuffleStatus);
            cooldowns.TogglePlaylistShuffle = CooldownSeconds(cooldowns.TogglePlaylistShuffle);
            cooldowns.AutoVoteStatus = CooldownSeconds(cooldowns.AutoVoteStatus);
            cooldowns.ToggleAutoVote = CooldownSeconds(cooldowns.ToggleAutoVote);
            cooldowns.Token = CooldownSeconds(cooldowns.Token);
            cooldowns.VodCommands = CooldownSeconds(cooldowns.VodCommands);
            cooldowns.ModVodCommands = CooldownSeconds(cooldowns.ModVodCommands);
            cooldowns.CommandHelp = CooldownSeconds(cooldowns.CommandHelp);

            ForceVoteSkip.DurationSeconds = Math.Clamp(ForceVoteSkip.DurationSeconds, MinVoteSeconds, 1800);
            Revote.DurationSeconds = Math.Clamp(Revote.DurationSeconds, MinVoteSeconds, 600);
            AutoVote.LeadTimeSeconds = Math.Clamp(AutoVote.LeadTimeSeconds, 60, 3600);
            AutoVote.DurationSeconds = Math.Clamp(AutoVote.DurationSeconds, MinVoteSeconds, 1800);
            VoteSkip.DurationSeconds = Math.Clamp(VoteSkip.DurationSeconds, MinVoteSeconds, 600);
            VoteSkip.NextVideoVoteDurationSeconds = Math.Clamp(VoteSkip.NextVideoVoteDurationSeconds, MinVoteSeconds, 1800);
            VoteSkip.RequiredPercent = Math.Clamp(VoteSkip.RequiredPercent, 1, 100);
            VoteSkip.CooldownMinutes = Math.Clamp(VoteSkip.CooldownMinutes, 1, 1440);
            VoteSkip.UserCooldownMinutes = Math.Clamp(VoteSkip.UserCooldownMinutes, 0, 1440);
            ChatterAverage.WindowMinutes = Math.Clamp(ChatterAverage.WindowMinutes, 5, 1440);
            ChatterAverage.BucketMinutes = Math.Clamp(ChatterAverage.BucketMinutes, 1, Math.Min(60, ChatterAverage.WindowMinutes));
        }
    }
}

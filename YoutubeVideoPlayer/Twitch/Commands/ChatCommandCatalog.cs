using System;
using System.Collections.Generic;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Twitch.Auth;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.Twitch.Commands
{
    /// <summary>
    /// The chat commands the bot answers, with their cooldowns from <c>twitchsettings.json</c>. A new command is one more
    /// line here (and a <see cref="TwitchSettings.CommandCooldownSettings"/> property if its cooldown is configurable).
    /// </summary>
    public static class ChatCommandCatalog
    {
        /// <param name="showNowPlaying">Brings the "now playing" card up (<c>!current</c>).</param>
        /// <param name="registered">
        /// The registered commands, read when the lists and the help run, so new commands appear there without changes.
        /// </param>
        public static IReadOnlyList<IChatCommand> Create(
            ILog log,
            TwitchSettings.CommandCooldownSettings cooldowns,
            IPlaybackControl playback,
            IPlaylistManager playlists,
            IAutoVoteControl autoVote,
            ITokenLifetime? tokens,
            INextVideoVote votes,
            ISkipVote voteSkip,
            IVoteRegistry voteRegistry,
            Action showNowPlaying,
            Func<IEnumerable<IChatCommand>> registered)
        {
            static TimeSpan Cooldown(int seconds) => TimeSpan.FromSeconds(seconds);

            return new IChatCommand[]
            {
                new CurrentCommand(playback, Cooldown(cooldowns.Current), showNowPlaying),
                new ForceSkipCommand(log, playback, Cooldown(cooldowns.PlaybackControl)),
                new ReloadCommand(playback, Cooldown(cooldowns.PlaybackControl)),
                new PlayCommand(log, playback, Cooldown(cooldowns.PlaybackControl)),
                new PauseCommand(playback, Cooldown(cooldowns.PlaybackControl)),
                new ShuffleStatusCommand(playlists, Cooldown(cooldowns.ShuffleStatus)),
                new ToggleShuffleCommand(log, playlists, Cooldown(cooldowns.ToggleShuffle)),
                new PlaylistCommand(playback, playlists, playlists, Cooldown(cooldowns.Playlist)),
                new SkipPlaylistCommand(log, playlists, Cooldown(cooldowns.PlaybackControl)),
                new PlaylistShuffleStatusCommand(playlists, Cooldown(cooldowns.PlaylistShuffleStatus)),
                new TogglePlaylistShuffleCommand(log, playlists, Cooldown(cooldowns.TogglePlaylistShuffle)),
                new AutoVoteStatusCommand(autoVote, Cooldown(cooldowns.AutoVoteStatus)),
                new ToggleAutoVoteCommand(autoVote, Cooldown(cooldowns.ToggleAutoVote)),
                new TokenCommand(tokens, Cooldown(cooldowns.Token)),
                new VodCommandsCommand(registered, Cooldown(cooldowns.VodCommands)),
                new ModVodCommandsCommand(registered, Cooldown(cooldowns.ModVodCommands)),
                new CommandHelpCommand(registered, Cooldown(cooldowns.CommandHelp)),
                new VoteSkipCommand(voteSkip, Cooldown(cooldowns.VoteSkip)),
                new VoteInfoCommand(voteRegistry, Cooldown(cooldowns.VoteInfo)),
                new ForceVoteSkipCommand(votes, voteSkip),
                new CancelVoteCommand(voteRegistry),
                // Ballots: not listed by !vodcommands, the votes name them.
                new VoteCommand(votes),
                new SkipBallotCommand(voteSkip),
                new StayBallotCommand(voteSkip)
            };
        }
    }
}

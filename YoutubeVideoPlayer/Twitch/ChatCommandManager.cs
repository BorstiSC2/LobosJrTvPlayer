using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>A chat command the bot reacts to.</summary>
    public interface IChatCommand
    {
        /// <summary>Command name in lower case, without the <c>!</c>.</summary>
        string Name { get; }

        /// <summary>
        /// If <c>true</c>, only moderators, the broadcaster and the users listed in
        /// <see cref="TwitchSettings.PrivilegedUsers"/> may use the command.
        /// </summary>
        bool RequiresModerator { get; }

        /// <summary>
        /// What the command does, in a sentence or two for viewers (no technical terms), posted by <c>!commandhelp</c>
        /// (except for <see cref="IsHidden"/> commands). Not a default member, so a new command cannot be registered without one.
        /// </summary>
        string Description { get; }

        /// <summary>Minimum time between two executions (shared by all users).</summary>
        TimeSpan Cooldown { get; }

        /// <summary>
        /// Commands with the same group share one cooldown timer: after one of them, none of them runs until the cooldown
        /// is over. <c>null</c> or empty (the default; also what NSubstitute fakes return): the command has its own timer.
        /// </summary>
        string? CooldownGroup => null;

        /// <summary>
        /// <c>true</c> if <c>!vodcommands</c> / <c>!modvodcommands</c> leave the command out: the ballots of a vote
        /// (<c>!vote</c>, <c>!skip</c>, <c>!stay</c>), which the vote itself names.
        /// </summary>
        bool IsHidden => false;

        /// <summary>Runs the command and returns the chat reply, or <c>null</c> for no reply.</summary>
        Task<string?> ExecuteAsync(ChatCommandContext context);
    }

    /// <summary>
    /// Routes chat commands from an <see cref="IChatChannel"/> to their <see cref="IChatCommand"/>,
    /// checking permissions and cooldowns, and posts the replies.
    /// </summary>
    public sealed class ChatCommandManager : IDisposable
    {
        /// <summary>The cooldown group of <c>!forceskip</c>, <c>!skipplaylist</c>, <c>!reload</c>, <c>!play</c> and <c>!pause</c>.</summary>
        public const string PlaybackControlCooldownGroup = "playbackControl";

        private readonly ILog _log;
        private readonly IChatChannel _chat;
        private readonly HashSet<string> _privilegedUsers;
        private readonly Dictionary<string, IChatCommand> _commands = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTimeOffset> _lastExecutionUtc = new(StringComparer.OrdinalIgnoreCase);
        private readonly TimeProvider _time;

        /// <param name="privilegedUsers">Login names or user IDs that count as moderators.</param>
        /// <param name="timeProvider">Clock for the cooldowns; <see cref="TimeProvider.System"/> by default.</param>
        public ChatCommandManager(
            ILog log,
            IChatChannel chat,
            IEnumerable<IChatCommand> commands,
            IEnumerable<string> privilegedUsers,
            TimeProvider? timeProvider = null)
        {
            _log = log;
            _chat = chat;
            _time = timeProvider ?? TimeProvider.System;
            _privilegedUsers = new HashSet<string>(privilegedUsers, StringComparer.OrdinalIgnoreCase);
            foreach (var command in commands)
            {
                // A second command with the same name would silently replace the first one.
                if (!_commands.TryAdd(command.Name, command))
                    throw new ArgumentException($"Two chat commands are named '!{command.Name}'.", nameof(commands));
            }

            _chat.CommandReceived += OnCommandReceived;
        }

        /// <summary>The registered commands, in the order they were registered (used to build the command lists).</summary>
        public IReadOnlyCollection<IChatCommand> Commands => _commands.Values;

        /// <summary>Moderators, the broadcaster and the users from the settings' allow list.</summary>
        public bool IsPrivileged(ChatCommandContext context) =>
            context.IsModerator
            || context.IsBroadcaster
            || _privilegedUsers.Contains(context.Username)
            || (!string.IsNullOrEmpty(context.UserId) && _privilegedUsers.Contains(context.UserId));

        private void OnCommandReceived(object? sender, ChatCommandContext context)
        {
            HandleAsync(context).FireAndForget(_log, $"Chat command !{context.Name} failed.");
        }

        private async Task HandleAsync(ChatCommandContext context)
        {
            if (!_commands.TryGetValue(context.Name, out var command))
                return;

            // The part of a command that is only for moderators ("on" and "off"), or null if it is not used here.
            var option = command is IModeratorOption candidate && candidate.IsUsedIn(context) ? candidate.Usage : null;
            var label = option == null ? command.Name : $"{command.Name} {option}";

            // Commands that need moderator rights are ignored silently for everybody else.
            if ((command.RequiresModerator || option != null) && !IsPrivileged(context))
            {
                _log.Log($"Ignored !{label} from {context.Username}: not a moderator.");
                return;
            }

            if (command.Cooldown > TimeSpan.Zero)
            {
                var group = command.CooldownGroup;
                // The part for moderators has a timer of its own, so a viewer who asks for the state does not block it.
                var key = string.IsNullOrEmpty(group) ? label : "group:" + group;
                var now = _time.GetUtcNow();
                if (_lastExecutionUtc.TryGetValue(key, out var last) && now - last < command.Cooldown)
                {
                    // Only for a shared timer: a command blocked by another one would otherwise look like it was lost.
                    if (!string.IsNullOrEmpty(group))
                        _log.Log($"Ignored !{command.Name} from {context.Username}: the shared '{group}' cooldown is running.");
                    return;
                }

                _lastExecutionUtc[key] = now;
                _log.Log($"Executing !{label} for {context.Username}.");
            }

            var reply = await command.ExecuteAsync(context);
            if (!string.IsNullOrWhiteSpace(reply))
            {
                foreach (var part in SplitMessage(reply))
                    await _chat.SendMessageAsync(part);
            }
        }

        /// <summary>Twitch accepts 500 characters per message; a longer reply (e.g. a long command list) is split at spaces.</summary>
        internal const int MaxMessageLength = 450;

        internal static IEnumerable<string> SplitMessage(string message)
        {
            var rest = message.Trim();
            while (rest.Length > MaxMessageLength)
            {
                var cut = rest.LastIndexOf(' ', MaxMessageLength);
                if (cut <= 0)
                    cut = MaxMessageLength;

                yield return rest[..cut].TrimEnd();
                rest = rest[cut..].TrimStart();
            }

            if (rest.Length > 0)
                yield return rest;
        }

        public void Dispose()
        {
            _chat.CommandReceived -= OnCommandReceived;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace YouTubeVideoPlayer.Twitch.Commands
{
    /// <summary>Builds the chat text of a command list from the commands that are registered at that moment.</summary>
    internal static class CommandList
    {
        public static string Describe(string heading, IEnumerable<string> commands)
        {
            var names = commands.Select(name => "!" + name).ToList();
            return names.Count == 0 ? $"{heading}: none." : $"{heading}: {string.Join(", ", names)}";
        }
    }

    /// <summary>
    /// <c>!vodcommands</c> (everybody): lists the other commands everybody may use (not itself). The list is
    /// built from the registered commands, so a new command shows up without changing this class.
    /// </summary>
    public sealed class VodCommandsCommand : IChatCommand
    {
        private readonly Func<IEnumerable<IChatCommand>> _commands;

        /// <param name="commands">All registered commands, asked for every time (the command manager is created after this command).</param>
        public VodCommandsCommand(Func<IEnumerable<IChatCommand>> commands, TimeSpan cooldown)
        {
            _commands = commands;
            Cooldown = cooldown;
        }

        public string Name => "vodcommands";

        public string Description =>
            "Lists all the commands everyone can use.";

        public bool RequiresModerator => false;

        public TimeSpan Cooldown { get; }

        public Task<string?> ExecuteAsync(ChatCommandContext context) =>
            Task.FromResult<string?>(CommandList.Describe("Commands", _commands().Where(c => !c.IsHidden && !c.RequiresModerator && !ReferenceEquals(c, this)).Select(c => c.Name)));
    }

    /// <summary>
    /// <c>!modvodcommands</c> (moderators, broadcaster and privileged users): lists the commands that only
    /// they may use (not itself). Like <see cref="VodCommandsCommand"/> it is built from the registered commands.
    /// </summary>
    public sealed class ModVodCommandsCommand : IChatCommand
    {
        private readonly Func<IEnumerable<IChatCommand>> _commands;

        /// <param name="commands">All registered commands, asked for every time (the command manager is created after this command).</param>
        public ModVodCommandsCommand(Func<IEnumerable<IChatCommand>> commands, TimeSpan cooldown)
        {
            _commands = commands;
            Cooldown = cooldown;
        }

        public string Name => "modvodcommands";

        public string Description =>
            "Lists all the commands only moderators can use.";

        public bool RequiresModerator => true;

        public TimeSpan Cooldown { get; }

        public Task<string?> ExecuteAsync(ChatCommandContext context) =>
            Task.FromResult<string?>(CommandList.Describe("Moderator commands", _commands().Where(c => !c.IsHidden && !ReferenceEquals(c, this)).SelectMany(ForModerators)));

        /// <summary>The command itself, or only its part for moderators ("shuffle on/off"); nothing if it has none.</summary>
        private static IEnumerable<string> ForModerators(IChatCommand command)
        {
            if (command.RequiresModerator)
                yield return command.Name;
            else if (command is IModeratorOption option)
                yield return $"{command.Name} {option.Usage}";
        }
    }
}

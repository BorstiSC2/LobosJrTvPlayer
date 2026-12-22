using System;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Twitch.Commands
{
    /// <summary>
    /// A command for something that is on or off: <c>!name</c> tells everybody the state, <c>!name on</c> and
    /// <c>!name off</c> change it (moderators, broadcaster and privileged users). On and off instead of a toggle, so two
    /// moderators who react at the same time do not cancel each other out.
    /// </summary>
    /// <remarks>Any other argument is ignored: the command tells the state.</remarks>
    public abstract class SwitchCommand : IChatCommand, IModeratorOption
    {
        private readonly ILog _log;

        protected SwitchCommand(ILog log, TimeSpan cooldown)
        {
            _log = log;
            Cooldown = cooldown;
        }

        public abstract string Name { get; }

        public abstract string Description { get; }

        public bool RequiresModerator => false; // only "on" and "off" do

        public TimeSpan Cooldown { get; }

        public string Usage => "on/off";

        public bool IsUsedIn(ChatCommandContext context) => Wanted(context) != null;

        protected abstract bool IsOn { get; }

        /// <summary>Why it cannot be changed at the moment (the chat reply); <c>null</c> if it can.</summary>
        protected virtual string? Obstacle => null;

        /// <summary>The chat reply when <see cref="Set"/> failed.</summary>
        protected abstract string FailedReply { get; }

        /// <summary>Changes (and saves) the state; only called with one that differs from <see cref="IsOn"/>.</summary>
        protected abstract void Set(bool on);

        /// <summary>The state in words.</summary>
        /// <param name="now">"now " after a change, otherwise empty: to be put before ON or OFF.</param>
        protected abstract string Describe(string now);

        public Task<string?> ExecuteAsync(ChatCommandContext context) => Task.FromResult<string?>(Reply(context));

        private string Reply(ChatCommandContext context)
        {
            if (Wanted(context) is not { } on)
                return Describe(string.Empty);

            if (Obstacle is { } obstacle)
                return obstacle;

            if (IsOn == on)
                return Describe(string.Empty);

            try
            {
                Set(on);
            }
            catch (Exception ex)
            {
                _log.Log($"!{Name} {(on ? "on" : "off")} failed.", ex);
                return FailedReply;
            }

            return Describe("now ");
        }

        /// <summary><c>true</c> for "on", <c>false</c> for "off", <c>null</c> for anything else.</summary>
        private static bool? Wanted(ChatCommandContext context)
        {
            var argument = context.Arguments.Count > 0 ? context.Arguments[0] : string.Empty;
            if (string.Equals(argument, "on", StringComparison.OrdinalIgnoreCase))
                return true;

            return string.Equals(argument, "off", StringComparison.OrdinalIgnoreCase) ? false : null;
        }
    }
}

using System;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.Twitch.Commands
{
    /// <summary>
    /// <c>!autovote</c>: tells whether the Autovote option is on, i.e. whether a vote for the next video starts by itself
    /// before a video ends; <c>on</c> / <c>off</c> switches it, like the checkbox in the control bar, which follows
    /// (see <see cref="SwitchCommand"/>).
    /// </summary>
    public sealed class AutoVoteCommand : SwitchCommand
    {
        private readonly IAutoVoteControl _autoVote;

        public AutoVoteCommand(ILog log, IAutoVoteControl autoVote, TimeSpan cooldown) : base(log, cooldown)
        {
            _autoVote = autoVote;
        }

        public override string Name => "autovote";

        public override string Description =>
            "Tells you whether Autovote is on. With Autovote, chat gets to vote on the next video a few minutes before each video ends. Moderators can change it with !autovote on or !autovote off.";

        protected override bool IsOn => _autoVote.Enabled;

        protected override string FailedReply => "Autovote could not be changed.";

        protected override void Set(bool on) => _autoVote.Enabled = on;

        protected override string Describe(string now) => _autoVote.Enabled
            ? $"Autovote is {now}ON: a vote for the next video starts {VoteFormat.Duration(_autoVote.LeadTime)} before the current video ends."
            : $"Autovote is {now}OFF: no vote starts by itself.";
    }
}

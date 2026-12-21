using System;
using System.Threading.Tasks;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>The Autovote switch, as the control bar and the chat commands <c>!autovotestatus</c> and <c>!toggleautovote</c> use it.</summary>
    public interface IAutoVoteControl
    {
        /// <summary>Whether a vote for the next video starts by itself before a video ends.</summary>
        bool Enabled { get; set; }

        /// <summary>How long before the end of a video the vote starts.</summary>
        TimeSpan LeadTime { get; }

        /// <summary><see cref="Enabled"/> changed (also by a chat command).</summary>
        event EventHandler? EnabledChanged;
    }

    /// <summary>
    /// The chat vote that picks the next video (implemented by <see cref="SkipVoteManager"/>): <c>!forcevoteskip</c>, the
    /// autovote, and the vote after a won <c>!voteskip</c>.
    /// </summary>
    public interface INextVideoVote : IVoteDisplay
    {
        /// <summary>Whether a vote runs (also while its options are still looked up).</summary>
        bool IsRunning { get; }

        /// <summary>How long a vote started without its own length runs.</summary>
        TimeSpan Duration { get; }

        /// <summary>Starts a vote whose winner plays right away; a reply for the chat if it could not be started.</summary>
        Task<string?> StartAsync(ChatCommandContext context);

        /// <inheritdoc cref="StartAsync(ChatCommandContext)"/>
        /// <param name="startedBy">Who started the vote, for the log (e.g. <c>!voteskip</c>).</param>
        /// <param name="duration">Length of the countdown; <see cref="Duration"/> by default.</param>
        Task<string?> StartAsync(string startedBy, TimeSpan? duration = null);

        /// <summary>
        /// Starts a vote about the video that plays <i>after</i> the current one; the winner is queued. A message if the
        /// vote could not be started, otherwise <c>null</c>.
        /// </summary>
        Task<string?> StartAfterCurrentAsync(TimeSpan duration, DateTimeOffset? mustEndBy = null, bool holdNextVideo = false);

        /// <summary>Registers a ballot (<c>!vote n</c>). A later ballot of the same viewer replaces the earlier one.</summary>
        void Vote(ChatCommandContext context);

        /// <summary>Cancels the running vote; the chat reply.</summary>
        string Cancel(ChatCommandContext context);

        /// <summary>What <c>!voteinfo</c> says about the running vote; <c>null</c> without one.</summary>
        string? DescribeForChat();
    }

    /// <summary>The chat vote about skipping the current video (<c>!voteskip</c>, implemented by <see cref="VoteSkipManager"/>).</summary>
    public interface ISkipVote : IVoteDisplay
    {
        /// <summary>Whether a vote runs (also a won one until the vote for the next video has started).</summary>
        bool IsRunning { get; }

        /// <summary>Starts a vote about skipping the current video; a reply for the chat if it could not be started.</summary>
        string? Start(ChatCommandContext context);

        /// <summary>Registers a <c>!skip</c> (<paramref name="skip"/> = <c>true</c>) or <c>!stay</c> ballot.</summary>
        void Vote(ChatCommandContext context, bool skip);

        /// <summary>Cancels a running vote (no result, no cooldown); the chat reply, or <c>null</c> if none runs.</summary>
        string? Cancel(ChatCommandContext context);

        /// <summary>What <c>!voteinfo</c> says about the running vote; <c>null</c> without one.</summary>
        string? DescribeForChat();
    }
}

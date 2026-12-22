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
        /// <param name="startedBy">Who started the vote, for the log (a login name, or e.g. <c>!voteskip</c>).</param>
        /// <param name="duration">Length of the countdown; <see cref="Duration"/> by default.</param>
        Task<string?> StartAsync(string startedBy, TimeSpan? duration = null);

        /// <summary>
        /// Starts a vote about the video that plays <i>after</i> the current one; the winner is queued. A message if the
        /// vote could not be started, otherwise <c>null</c>.
        /// </summary>
        Task<string?> StartAfterCurrentAsync(TimeSpan duration, DateTimeOffset? mustEndBy = null, bool holdNextVideo = false);

        /// <summary>
        /// Registers a ballot for option <paramref name="option"/> (1-based, <c>!vote n</c>); a number that is not an option
        /// is ignored. A later ballot of the same viewer replaces the earlier one.
        /// </summary>
        void Vote(ChatUser voter, int option);

        /// <summary>Cancels the running vote; the chat reply.</summary>
        string Cancel(ChatUser cancelledBy);

        /// <summary>What <c>!voteinfo</c> says about the running vote; <c>null</c> without one.</summary>
        string? DescribeForChat();
    }

    /// <summary>A vote's countdown has started.</summary>
    /// <param name="Duration">The length of the countdown.</param>
    /// <param name="EndsAt">When it ends, on the manager's clock.</param>
    public sealed record VoteCountdownStarted(VoteKind Kind, TimeSpan Duration, DateTimeOffset EndsAt);

    /// <summary>A vote ended with a result.</summary>
    /// <param name="Passed">For a skip vote whether the chat voted to skip; <c>null</c> for a vote for a video (it always has a winner).</param>
    public sealed record VoteEnded(VoteKind Kind, bool? Passed);

    /// <summary>
    /// The course of a vote, for whatever follows it (the audio cues): its countdown starts, then it either ends with a
    /// result or is cancelled. Implemented by <see cref="SkipVoteManager"/> and <see cref="VoteSkipManager"/>; raised on the
    /// UI thread.
    /// </summary>
    public interface IVoteLifecycle
    {
        /// <summary>The countdown started (for the vote for a video: once its last option is in the chat).</summary>
        event EventHandler<VoteCountdownStarted>? CountdownStarted;

        /// <summary>The countdown is over and the result is known (raised before it is acted on).</summary>
        event EventHandler<VoteEnded>? Ended;

        /// <summary>A vote whose countdown had started ended without a result (cancelled, failed, interrupted, closing).</summary>
        event EventHandler<VoteKind>? Cancelled;
    }

    /// <summary>The chat vote about skipping the current video (<c>!voteskip</c>, implemented by <see cref="VoteSkipManager"/>).</summary>
    public interface ISkipVote : IVoteDisplay
    {
        /// <summary>Whether a vote runs (also a won one until the vote for the next video has started).</summary>
        bool IsRunning { get; }

        /// <summary>Starts a vote about skipping the current video; a reply for the chat if it could not be started.</summary>
        string? Start(ChatUser startedBy);

        /// <summary>Registers a <c>!skip</c> (<paramref name="skip"/> = <c>true</c>) or <c>!stay</c> ballot.</summary>
        void Vote(ChatUser voter, bool skip);

        /// <summary>Cancels a running vote (no result, no cooldown); the chat reply, or <c>null</c> if none runs.</summary>
        string? Cancel(ChatUser cancelledBy);

        /// <summary>What <c>!voteinfo</c> says about the running vote; <c>null</c> without one.</summary>
        string? DescribeForChat();
    }
}

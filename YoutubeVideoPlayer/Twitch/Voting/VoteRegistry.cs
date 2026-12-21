using System.Collections.Generic;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>
    /// All chat votes together: only one runs at a time, so whatever asks "is a vote running?", "what does it look like?"
    /// or "cancel it" asks here (<c>!cancelvote</c>, <c>!voteinfo</c>, the automatic playlist swap, the vote ticker).
    /// </summary>
    public interface IVoteRegistry
    {
        /// <summary>Whether any vote runs (also one that is still being prepared).</summary>
        bool IsAnyRunning { get; }

        /// <summary>The votes the ticker can show, the <c>!voteskip</c> vote first (it hands over to the next-video vote).</summary>
        IReadOnlyList<IVoteDisplay> Displays { get; }

        /// <summary>What <c>!voteinfo</c> says about the running vote; <c>null</c> without one.</summary>
        string? DescribeForChat();

        /// <summary>Cancels the running vote (a <c>!voteskip</c> vote first); the chat reply.</summary>
        string Cancel(ChatUser cancelledBy);
    }

    /// <inheritdoc cref="IVoteRegistry"/>
    public sealed class VoteRegistry : IVoteRegistry
    {
        private readonly INextVideoVote _nextVideo;
        private readonly ISkipVote? _skip;

        /// <param name="skip">The <c>!voteskip</c> vote; <c>null</c> if there is none.</param>
        public VoteRegistry(INextVideoVote nextVideo, ISkipVote? skip)
        {
            _nextVideo = nextVideo;
            _skip = skip;
            Displays = skip == null ? new IVoteDisplay[] { nextVideo } : new IVoteDisplay[] { skip, nextVideo };
        }

        public bool IsAnyRunning => _nextVideo.IsRunning || _skip is { IsRunning: true };

        public IReadOnlyList<IVoteDisplay> Displays { get; }

        public string? DescribeForChat() => _skip?.DescribeForChat() ?? _nextVideo.DescribeForChat();

        public string Cancel(ChatUser cancelledBy) => _skip?.Cancel(cancelledBy) ?? _nextVideo.Cancel(cancelledBy);
    }
}

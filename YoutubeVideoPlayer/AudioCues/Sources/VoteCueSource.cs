using System;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.AudioCues.Sources
{
    /// <summary>
    /// The votes of one vote manager (<see cref="IVoteLifecycle"/>): <see cref="CueEvent.NextVideoVote"/>,
    /// <see cref="CueEvent.AutoVote"/> and <see cref="CueEvent.SkipVote"/>, from the start of the countdown to the result.
    /// </summary>
    public sealed class VoteCueSource : ICueEventSource
    {
        private readonly IVoteLifecycle _votes;
        private readonly TimeProvider _time;
        private object? _instance; // the vote whose countdown runs (a manager runs one at a time)

        public VoteCueSource(IVoteLifecycle votes, TimeProvider time)
        {
            _votes = votes;
            _time = time;
            _votes.CountdownStarted += OnCountdownStarted;
            _votes.Ended += OnEnded;
            _votes.Cancelled += OnCancelled;
        }

        public event EventHandler<CueOccurrence>? Occurred;

        /// <summary>The cue event of a kind of vote.</summary>
        public static CueEvent EventOf(VoteKind kind) => kind switch
        {
            VoteKind.NextVideo => CueEvent.NextVideoVote,
            VoteKind.VideoAfterCurrent => CueEvent.AutoVote,
            VoteKind.Skip => CueEvent.SkipVote,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };

        private void OnCountdownStarted(object? sender, VoteCountdownStarted e)
        {
            _instance = new object();
            Occurred?.Invoke(this, new CueOccurrence(
                EventOf(e.Kind), CuePhase.Start, _instance, _time.GetUtcNow(), Length: e.Duration, EndsAt: e.EndsAt));
        }

        private void OnEnded(object? sender, VoteEnded e)
        {
            if (Take() is not { } instance)
                return;

            var outcome = e.Passed switch
            {
                true => CueOutcome.Passed,
                false => CueOutcome.Failed,
                null => CueOutcome.Any
            };
            Occurred?.Invoke(this, new CueOccurrence(EventOf(e.Kind), CuePhase.End, instance, _time.GetUtcNow(), Outcome: outcome));
        }

        private void OnCancelled(object? sender, VoteKind kind)
        {
            if (Take() is { } instance)
                Occurred?.Invoke(this, new CueOccurrence(EventOf(kind), CuePhase.Cancelled, instance, _time.GetUtcNow()));
        }

        private object? Take()
        {
            var instance = _instance;
            _instance = null;
            return instance;
        }

        public void Dispose()
        {
            _votes.CountdownStarted -= OnCountdownStarted;
            _votes.Ended -= OnEnded;
            _votes.Cancelled -= OnCancelled;
        }
    }
}

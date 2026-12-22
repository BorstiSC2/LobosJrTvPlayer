using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>
    /// <c>!voteskip</c>: any viewer can ask the chat whether the current video is skipped. The chat answers with
    /// <c>!skip</c> or <c>!stay</c>. Skipping needs more <c>!skip</c> than <c>!stay</c> and at least a share
    /// (<see cref="Percent"/>) of the average unique chatters (taken when the vote starts). If it succeeds, the regular
    /// vote for the next video (<see cref="SkipVoteManager"/>) starts at once. Whatever the result, <c>!voteskip</c>
    /// cannot be used for <see cref="Cooldown"/> after it, and not by the viewer who started the vote for longer
    /// (<see cref="IViewerCooldown"/>).
    /// </summary>
    /// <remarks>
    /// <para>All members must be called on the UI thread (chat commands and player events are delivered there).</para>
    /// <para>
    /// The starter's own ballot counts as <c>!skip</c>. A vote that is interrupted (the video changed, or a moderator
    /// cancelled it) has no result and starts no cooldown.
    /// </para>
    /// </remarks>
    public sealed class VoteSkipManager : ISkipVote, IVoteLifecycle, IDisposable
    {
        private const string SendFailedLog = "Sending a vote-skip message to the chat failed.";

        private readonly ILog _log;
        private readonly IChatChannel _chat;
        private readonly IPlaybackTransport _playback;
        private readonly INextVideoVote _votes;
        private readonly Func<double> _averageChatters;
        private readonly IViewerCooldown _starters;
        private readonly TimeProvider _time;
        private VoteSkipSession? _session;
        private DateTimeOffset _cooldownUntil = DateTimeOffset.MinValue;
        private bool _disposed;

        /// <param name="averageChatters">The rolling average of unique chatters (<see cref="ChatActivityTracker.AverageUniqueChatters"/>).</param>
        /// <param name="duration">How long the chat can vote.</param>
        /// <param name="cooldown">How long <c>!voteskip</c> is blocked for everyone after a vote with a result.</param>
        /// <param name="starterCooldown">How long the viewer who started a vote with a result cannot start another one.</param>
        /// <param name="percent">The share of the average chatters (1-100) that has to vote <c>!skip</c>.</param>
        public VoteSkipManager(
            ILog log,
            IChatChannel chat,
            IPlaybackTransport playback,
            INextVideoVote votes,
            Func<double> averageChatters,
            TimeSpan duration,
            TimeSpan cooldown,
            IViewerCooldown starterCooldown,
            int percent,
            TimeProvider? timeProvider = null)
        {
            _log = log;
            _chat = chat;
            _playback = playback;
            _votes = votes;
            _averageChatters = averageChatters;
            Duration = duration;
            Cooldown = cooldown;
            _starters = starterCooldown;
            Percent = Math.Clamp(percent, 1, 100);
            _time = timeProvider ?? TimeProvider.System;

            _playback.NowPlayingChanged += OnNowPlayingChanged;
        }

        public TimeSpan Duration { get; }

        /// <summary>
        /// How long the vote for the next video runs that a won vote-skip starts; <see cref="SkipVoteManager.Duration"/> if
        /// not set (<c>voteSkip.nextVideoVoteDurationSeconds</c>).
        /// </summary>
        public TimeSpan? NextVideoVoteDuration { get; init; }

        public TimeSpan Cooldown { get; }

        public int Percent { get; }

        public bool IsRunning => _session != null;

        public event EventHandler? DisplayChanged;

        /// <inheritdoc/>
        public event EventHandler<VoteCountdownStarted>? CountdownStarted;

        /// <inheritdoc/>
        public event EventHandler<VoteEnded>? Ended;

        /// <inheritdoc/>
        public event EventHandler<VoteKind>? Cancelled;

        /// <summary>The running vote for the vote ticker; <c>null</c> without one.</summary>
        public VoteDisplay? Display
        {
            get
            {
                var session = _session;
                if (session == null)
                    return null;

                var (skip, stay) = session.Count();
                var left = VoteCountdown.TimeLeft(session.EndsAt, _time);
                return new VoteDisplay(
                    VoteKind.Skip,
                    new[] { new VoteDisplayOption(null, "!skip", "!skip", skip), new VoteDisplayOption(null, "!stay", "!stay", stay) },
                    left,
                    VoteFormat.Shorten(session.Video.Title),
                    session.Required,
                    VoteCountdown.IsEnding(session.Warned, Duration, left));
            }
        }

        private void OnDisplayChanged() => DisplayChanged?.Invoke(this, EventArgs.Empty);

        /// <summary>How long <c>!voteskip</c> is still blocked for everyone after the last vote with a result; zero if it is not.</summary>
        public TimeSpan CooldownRemaining
        {
            get
            {
                var left = _cooldownUntil - _time.GetUtcNow();
                return left > TimeSpan.Zero ? left : TimeSpan.Zero;
            }
        }

        /// <summary>The number of <c>!skip</c> votes needed with the given average of unique chatters (at least one).</summary>
        public int RequiredVotes(double averageChatters) =>
            Math.Max(1, (int)Math.Ceiling(Math.Round(averageChatters * Percent / 100.0, 6)));

        /// <summary>Starts a vote about skipping the current video. Returns a reply for the chat if it could not be started.</summary>
        public string? Start(ChatUser startedBy)
        {
            if (_disposed)
                return null;

            if (_session != null)
                return "A !voteskip vote is already running – type !skip or !stay.";

            if (_votes.IsRunning)
                return "A vote is already running – !voteinfo shows it.";

            // The longer wait counts: nobody is told to come back at a time at which they are refused again.
            var cooldown = CooldownRemaining;
            var ownCooldown = _starters.Remaining(startedBy);
            if (ownCooldown > cooldown)
                return $"{startedBy.DisplayName}, you can start another !voteskip in {VoteFormat.Wait(ownCooldown)}.";

            if (cooldown > TimeSpan.Zero)
                return $"!voteskip can be used again in {VoteFormat.Wait(cooldown)}.";

            var current = _playback.Current;
            if (current == null || _playback.IsStandby || _playback.IsWaitingForHold)
                return "There is no video to skip right now.";

            var average = Math.Max(0, _averageChatters());
            var session = new VoteSkipSession(startedBy, current, RequiredVotes(average), average, _time.GetUtcNow() + Duration);
            session.Ballots.Cast(startedBy.Key, true); // the starter wants to skip
            _session = session;
            OnDisplayChanged();
            CountdownStarted?.Invoke(this, new VoteCountdownStarted(VoteKind.Skip, Duration, session.EndsAt));

            _log.Log($"Vote-skip started by {startedBy.Login} for \"{current.Title}\": needs {session.Required} !skip votes (average {average:0.##} chatters).");
            VoteCountdown.GuardAsync(() => RunAsync(session), () => EndSession(session))
                .FireAndForget(_log, "The vote-skip failed.");
            return null;
        }

        /// <summary>Registers a <c>!skip</c> (<paramref name="skip"/> = <c>true</c>) or <c>!stay</c> ballot. A later ballot replaces an earlier one.</summary>
        public void Vote(ChatUser voter, bool skip)
        {
            var session = _session;
            if (session == null || session.Decided)
                return;

            if (session.Ballots.Cast(voter.Key, skip))
                OnDisplayChanged();
        }

        /// <summary>Cancels a running vote (no result, no cooldown). Returns the chat reply, or <c>null</c> if none runs.</summary>
        public string? Cancel(ChatUser cancelledBy)
        {
            var session = _session;
            if (session == null)
                return null;

            EndSession(session);
            _log.Log($"Vote-skip cancelled by {cancelledBy.Login}.");
            return $"The !voteskip vote was cancelled by {cancelledBy.DisplayName}.";
        }

        /// <summary>What <c>!voteinfo</c> says about the running vote; <c>null</c> without one.</summary>
        public string? DescribeForChat()
        {
            var session = _session;
            if (session == null)
                return null;

            if (session.Decided)
                return $"The chat voted to skip \"{VoteFormat.Shorten(session.Video.Title)}\" – the vote for the next video is starting.";

            var (skip, stay) = session.Count();
            return $"Vote to skip \"{VoteFormat.Shorten(session.Video.Title)}\": !skip {skip}, !stay {stay} – skipping needs " +
                   $"{Votes(session.Required)} and more !skip than !stay. " +
                   $"{VoteFormat.TimeLeft(session.EndsAt - _time.GetUtcNow())} left.";
        }

        private async Task RunAsync(VoteSkipSession session)
        {
            var token = session.Cancellation.Token;
            var title = VoteFormat.Shorten(session.Video.Title);

            await SendAsync(
                $"{session.StartedBy.DisplayName} wants to skip \"{title}\"! Type !skip or !stay. Skipping needs more !skip than !stay and at least " +
                $"{Votes(session.Required)} ({Percent}% of ~{session.Average.ToString("0.#", CultureInfo.InvariantCulture)} recent chatters). " +
                $"Voting ends in {VoteFormat.Duration(Duration)}.");

            // Remind the chat halfway through longer votes (the same rule as the vote for the next video); the ticker shows the
            // vote is ending from the same moment.
            await VoteCountdown.RunAsync(Duration, _time, async left =>
            {
                session.Warned = true;
                OnDisplayChanged();
                var (skipSoFar, staySoFar) = session.Count();
                await SendAsync(
                    $"{VoteFormat.Duration(left)} left to vote on skipping \"{title}\": " +
                    $"!skip {skipSoFar}, !stay {staySoFar} – type !skip or !stay.");
            }, token);

            if (token.IsCancellationRequested)
                return;

            session.Decided = true; // no more ballots
            _cooldownUntil = _time.GetUtcNow() + Cooldown;
            _starters.Start(session.StartedBy);
            var (skip, stay) = session.Count();
            Ended?.Invoke(this, new VoteEnded(VoteKind.Skip, skip > stay && skip >= session.Required));

            if (skip > stay && skip >= session.Required)
            {
                // The result stays on the ticker until the vote for the next video shows: no gap in between, in which the
                // strip would collapse and the "now playing" card could come up for a moment.
                _log.Log($"Vote-skip succeeded: !skip {skip}, !stay {stay} (needed {session.Required}).");
                await SendAsync($"The chat voted to skip \"{title}\" (!skip {skip}, !stay {stay})!");
                if (token.IsCancellationRequested)
                    return; // cancelled (!cancelvote) or closing meanwhile

                await StartNextVideoVoteAsync(session);
                return;
            }

            EndSession(session);
            var again = $"!voteskip can be used again in {VoteFormat.Wait(Cooldown)}.";
            var message = skip > stay
                ? $"!skip won {skip}:{stay}, but it needed {Votes(session.Required)} – \"{title}\" stays. {again}"
                : $"The chat voted to stay (!stay {stay}, !skip {skip}) – \"{title}\" keeps playing. {again}";
            _log.Log($"Vote-skip failed: !skip {skip}, !stay {stay} (needed {session.Required}).");
            await SendAsync(message);
        }

        /// <summary>The chat wants another video: it votes which one. If that vote cannot start, the next video plays.</summary>
        private async Task StartNextVideoVoteAsync(VoteSkipSession session)
        {
            // The new vote shows ("being prepared") before this one goes, in the same step, so the ticker never empties.
            var start = _votes.StartAsync("!voteskip", NextVideoVoteDuration);
            EndSession(session);

            var reply = await start;
            if (reply == null)
                return;

            _log.Log($"The vote for the next video did not start after a vote-skip: {reply}");
            if (_votes.IsRunning)
                return; // another vote picks the next video anyway

            await SendAsync("Skipping to the next video.");
            await _playback.SkipAsync();
        }

        private void OnNowPlayingChanged(object? sender, NowPlaying video)
        {
            var session = _session;
            if (session == null || session.Decided || ReferenceEquals(video, session.Video))
                return; // a decided vote starts the vote for the next video anyway

            // The video the vote was about is gone: there is nothing left to skip.
            EndSession(session);
            _log.Log("Vote-skip ended: the video changed.");
            SendAsync("The video changed – the !voteskip vote has ended.").FireAndForget(_log, "Sending a vote-skip message failed.");
        }

        /// <summary>A failing chat must not stop the vote.</summary>
        private Task SendAsync(string message) => _chat.TrySendAsync(_log, message, SendFailedLog);

        private void EndSession(VoteSkipSession session)
        {
            var wasRunning = ReferenceEquals(_session, session);
            if (wasRunning)
                _session = null;

            session.Cancellation.Cancel();
            if (wasRunning)
                OnDisplayChanged();

            // A vote without a result: cancelled, failed, the video changed, or the app closes.
            if (wasRunning && !session.Decided)
                Cancelled?.Invoke(this, VoteKind.Skip);
        }

        private static string Votes(int count) => VoteFormat.Count(count, "!skip vote");

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _playback.NowPlayingChanged -= OnNowPlayingChanged;
            if (_session != null)
                EndSession(_session);
        }

        private sealed class VoteSkipSession
        {
            public VoteSkipSession(ChatUser startedBy, NowPlaying video, int required, double average, DateTimeOffset endsAt)
            {
                StartedBy = startedBy;
                Video = video;
                Required = required;
                Average = average;
                EndsAt = endsAt;
            }

            /// <summary>The viewer who typed <c>!voteskip</c>.</summary>
            public ChatUser StartedBy { get; }

            /// <summary>The video the vote is about.</summary>
            public NowPlaying Video { get; }

            /// <summary>The warning halfway through has been posted.</summary>
            public bool Warned { get; set; }

            /// <summary>The <c>!skip</c> votes needed (taken when the vote started).</summary>
            public int Required { get; }

            /// <summary>The average of unique chatters when the vote started.</summary>
            public double Average { get; }

            public DateTimeOffset EndsAt { get; }

            /// <summary>The countdown is over: no more ballots; a won vote waits until the vote for the next video shows.</summary>
            public bool Decided { get; set; }

            public CancellationTokenSource Cancellation { get; } = new();

            /// <summary>Each viewer's ballot: <c>true</c> for <c>!skip</c>, <c>false</c> for <c>!stay</c>.</summary>
            public BallotBox<bool> Ballots { get; } = new();

            public (int Skip, int Stay) Count()
            {
                var skip = Ballots.CountOf(true);
                return (skip, Ballots.Count - skip);
            }
        }
    }
}

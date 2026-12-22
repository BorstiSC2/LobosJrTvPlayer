using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// Decides when each cue plays: on every moment a source reports, it asks the cue's trigger (<see cref="CueTriggerFactory"/>)
    /// and plays it now, keeps it for a time on the clock, or for a position in the video. Due cues go to the
    /// <see cref="IClipQueue"/>, those due at the same moment by <see cref="AudioCueEntry.Order"/> (then their place in the
    /// file). A cue plays at most once per run of its event; a changed file plans the running events again without
    /// repeating what has played or has passed.
    /// </summary>
    /// <remarks>Lives on the UI thread; the times run on the injected clock.</remarks>
    public sealed class AudioCueScheduler : IDisposable
    {
        private readonly ILog _log;
        private readonly IReadOnlyList<ICueEventSource> _sources;
        private readonly ICueConfig _config;
        private readonly IClipQueue _queue;
        private readonly IPositionTimeline _timeline;
        private readonly TimeProvider _time;
        private readonly ContextTimer _timer;

        /// <summary>The start of each event that has not ended yet (re-planned when the file changes).</summary>
        private readonly Dictionary<CueEvent, CueOccurrence> _running = new();

        private readonly HashSet<(string Key, object Instance)> _played = new();
        private readonly List<Pending> _pending = new();
        private bool _disposed;

        public AudioCueScheduler(
            ILog log, IEnumerable<ICueEventSource> sources, ICueConfig config, IClipQueue queue, IPositionTimeline timeline,
            TimeProvider? timeProvider = null)
        {
            _log = log;
            var context = SynchronizationContext.Current
                ?? throw new InvalidOperationException("AudioCueScheduler must be created on the UI thread.");

            _sources = sources.ToList();
            _config = config;
            _queue = queue;
            _timeline = timeline;
            _time = timeProvider ?? TimeProvider.System;
            _timer = new ContextTimer(context, Timeout.InfiniteTimeSpan, periodic: false, OnTimer, _time);

            foreach (var source in _sources)
                source.Occurred += OnOccurred;
            _config.Changed += OnConfigChanged;
            _timeline.Moved += OnMoved;
        }

        /// <summary>How many cues wait for their time or position (tests).</summary>
        internal int PendingCount => _pending.Count;

        private void OnOccurred(object? sender, CueOccurrence occurrence)
        {
            if (_disposed)
                return;

            switch (occurrence.Phase)
            {
                case CuePhase.Start:
                    // One run of an event at a time: a new video (or vote, ...) ends what was left of the one before.
                    if (_running.TryGetValue(occurrence.Event, out var before) && !ReferenceEquals(before.Instance, occurrence.Instance))
                        Forget(before.Instance);
                    _running[occurrence.Event] = occurrence;
                    ForgetFinishedRuns();
                    Plan(occurrence, replay: false);
                    break;

                case CuePhase.End:
                    // What was planned before the end has had its time; only the end and after it are left.
                    _pending.RemoveAll(p => ReferenceEquals(p.Instance, occurrence.Instance));
                    RemoveRunning(occurrence);
                    Plan(occurrence, replay: false);
                    break;

                case CuePhase.Cancelled:
                    RemoveRunning(occurrence);
                    Forget(occurrence.Instance);
                    break;
            }

            Reschedule();
        }

        private void RemoveRunning(CueOccurrence occurrence)
        {
            if (_running.TryGetValue(occurrence.Event, out var start) && ReferenceEquals(start.Instance, occurrence.Instance))
                _running.Remove(occurrence.Event);
        }

        private void Forget(object instance)
        {
            _pending.RemoveAll(p => ReferenceEquals(p.Instance, instance));
            _played.RemoveWhere(p => ReferenceEquals(p.Instance, instance));
        }

        /// <summary>Drops the "played" marks of runs that are over and wait for nothing (an app that runs for days).</summary>
        private void ForgetFinishedRuns() =>
            _played.RemoveWhere(p => !_running.Values.Any(r => ReferenceEquals(r.Instance, p.Instance))
                                     && !_pending.Any(q => ReferenceEquals(q.Instance, p.Instance)));

        /// <param name="replay">
        /// Planning a running event again after the file changed: its moments up to now have passed, so nothing plays at
        /// once and no time in the past is kept.
        /// </param>
        private void Plan(CueOccurrence occurrence, bool replay)
        {
            var now = _time.GetUtcNow();
            var due = new List<ActiveCue>();
            foreach (var cue in _config.Cues)
            {
                if (cue.Entry.Event != occurrence.Event || _played.Contains((cue.Key, occurrence.Instance)))
                    continue;

                if (occurrence.Phase == CuePhase.End && cue.Entry.Outcome != CueOutcome.Any && cue.Entry.Outcome != occurrence.Outcome)
                    continue;

                var plan = CueTriggerFactory.For(cue.Entry.Anchor).Plan(cue, occurrence);
                switch (plan.Kind)
                {
                    case CuePlanKind.Now when !replay:
                        due.Add(cue);
                        break;
                    case CuePlanKind.AtTime when plan.At > now:
                        _pending.Add(new Pending(cue, occurrence, plan.At, null));
                        break;
                    case CuePlanKind.AtPosition:
                        _pending.Add(new Pending(cue, occurrence, null, plan.Position));
                        break;
                }
            }

            Play(due, occurrence.Instance);
        }

        private void Play(List<ActiveCue> cues, object instance)
        {
            if (cues.Count == 0)
                return;

            var ordered = cues.OrderBy(c => c.Entry.Order).ThenBy(c => c.Index).ToList();
            foreach (var cue in ordered)
                _played.Add((cue.Key, instance));
            _queue.Enqueue(ordered);
        }

        private void PlayDue(IEnumerable<Pending> due)
        {
            // Several runs may be due together (rare): each keeps its own "played" marks.
            foreach (var group in due.GroupBy(p => p.Instance))
                Play(group.Select(p => p.Cue).ToList(), group.Key);
        }

        private void OnTimer()
        {
            if (_disposed)
                return;

            var now = _time.GetUtcNow();
            var due = _pending.Where(p => p.At is { } at && at <= now)
                .OrderBy(p => p.At)
                .ToList();
            _pending.RemoveAll(due.Contains);
            PlayDue(due);
            Reschedule();
        }

        private void OnMoved(object? sender, PositionStep step)
        {
            if (_disposed)
                return;

            var due = _pending.Where(p => p.Position is { } position && ReferenceEquals(p.Instance, step.Instance)
                                          && step.From < position && position <= step.To)
                .OrderBy(p => p.Position)
                .ToList();
            if (due.Count == 0)
                return;

            _pending.RemoveAll(due.Contains);
            PlayDue(due);
            Reschedule();
        }

        private void OnConfigChanged(object? sender, EventArgs e)
        {
            if (_disposed)
                return;

            // The running events, and those that have ended but still have something planned after their end.
            var occurrences = _running.Values.Concat(_pending.Select(p => p.Occurrence)).Distinct().ToList();
            _pending.Clear();
            foreach (var occurrence in occurrences)
                Plan(occurrence, replay: true);
            Reschedule();
        }

        /// <summary>The clock timer for the next time, and the position watch while a cue waits for a position.</summary>
        private void Reschedule()
        {
            if (_pending.Min(p => p.At) is { } next)
                _timer.Start(next - _time.GetUtcNow());
            else
                _timer.Stop();

            if (_pending.Any(p => p.Position != null))
                _timeline.Start();
            else
                _timeline.Stop();
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            foreach (var source in _sources)
                source.Occurred -= OnOccurred;
            _config.Changed -= OnConfigChanged;
            _timeline.Moved -= OnMoved;
            _timer.Dispose();
            _pending.Clear();
        }

        /// <summary>A cue that waits for a time (<see cref="At"/>) or a position in the video (<see cref="Position"/>).</summary>
        private sealed record Pending(ActiveCue Cue, CueOccurrence Occurrence, DateTimeOffset? At, TimeSpan? Position)
        {
            public object Instance => Occurrence.Instance;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>Where due cues go to be played.</summary>
    public interface IClipQueue : IDisposable
    {
        /// <summary>Queues cues that are due now, in the order given (they play one after another).</summary>
        void Enqueue(IReadOnlyList<ActiveCue> cues);
    }

    /// <summary>
    /// Plays the due cues one after another: the video's sound goes down (<see cref="BackgroundDucker"/>), after a short pause
    /// the clip plays (<see cref="ClipSession"/>, one at a time), and after the last one the sound comes back. A cue that waited longer than
    /// <see cref="AudioCueDefaults.MaxQueueDelaySeconds"/> for the others is dropped.
    /// </summary>
    /// <remarks>Lives on the UI thread; a <see cref="ContextTimer"/> on the injected clock moves the fades on while anything plays.</remarks>
    public sealed class ClipQueue : IClipQueue
    {
        /// <summary>How often the fades move on (about 33 steps a second: smooth to the ear).</summary>
        public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(30);

        private readonly ILog _log;
        private readonly IClipPlayer _player;
        private readonly IVolumeControl _playerVolume;
        private readonly ICueConfig _config;
        private readonly TimeProvider _time;
        private readonly BackgroundDucker _ducker;
        private readonly ContextTimer _timer;
        private readonly Queue<(ActiveCue Cue, DateTimeOffset Due)> _pending = new();
        private Upcoming? _upcoming;
        private ClipSession? _current;
        private TimeSpan _restoreFade;
        private bool _starting;
        private bool _disposed;

        public ClipQueue(
            ILog log, IClipPlayer player, IBackgroundVolume background, IVolumeControl playerVolume, ICueConfig config,
            TimeProvider? timeProvider = null)
        {
            _log = log;
            var context = SynchronizationContext.Current
                ?? throw new InvalidOperationException("ClipQueue must be created on the UI thread.");

            _player = player;
            _playerVolume = playerVolume;
            _config = config;
            _time = timeProvider ?? TimeProvider.System;
            _ducker = new BackgroundDucker(background, _time.GetUtcNow());
            _timer = new ContextTimer(context, TickInterval, periodic: true, OnTick, _time);
        }

        /// <summary>The cue whose clip plays now; <c>null</c> while none does.</summary>
        public ActiveCue? Playing => _current?.Cue;

        /// <summary>How many cues wait.</summary>
        public int Waiting => _pending.Count;

        public void Enqueue(IReadOnlyList<ActiveCue> cues)
        {
            if (_disposed || cues.Count == 0)
                return;

            var now = _time.GetUtcNow();
            foreach (var cue in cues)
                _pending.Enqueue((cue, now));

            if (_current == null && _upcoming == null && !_starting)
                PrepareNext(now);

            if (!_timer.IsRunning)
                _timer.Start();
        }

        private void OnTick()
        {
            if (_starting)
                return;

            var now = _time.GetUtcNow();
            if (_current != null && _current.Tick(now))
            {
                _current = null;
                PrepareNext(now);
            }
            else if (_upcoming is { } upcoming && now >= upcoming.StartAt)
            {
                _upcoming = null;
                if (!TryStart(upcoming, now))
                    PrepareNext(now);
            }

            _ducker.Tick(now);
            if (_current == null && _upcoming == null && _pending.Count == 0 && _ducker.IsSettled(now))
                _timer.Stop();
        }

        /// <summary>
        /// Lowers the video's sound for the next waiting cue; its clip starts once the sound is down and the pause is over, or
        /// at once if there is nothing to lower. With no cue left the sound comes back.
        /// </summary>
        private void PrepareNext(DateTimeOffset now)
        {
            while (_pending.Count > 0)
            {
                var (cue, due) = _pending.Dequeue();
                var maxDelay = TimeSpan.FromSeconds(_config.Defaults.MaxQueueDelaySeconds);
                if (now - due > maxDelay)
                {
                    _log.Log($"Audio cue \"{cue.Name}\" dropped: it waited {(now - due).TotalSeconds:0} s for other clips (at most {maxDelay.TotalSeconds:0} s).");
                    continue;
                }

                var effective = EffectiveCue.Resolve(cue.Entry, _config.Defaults);
                var wait = _ducker.IsAbove(effective.BackgroundFactor)
                    ? effective.BackgroundFadeOut + effective.ClipDelay
                    : TimeSpan.Zero;
                _ducker.FadeTo(effective.BackgroundFactor, effective.BackgroundFadeOut, now);
                _restoreFade = effective.BackgroundFadeIn;

                var upcoming = new Upcoming(cue, effective, now + wait);
                if (wait > TimeSpan.Zero)
                {
                    _upcoming = upcoming;
                    return;
                }

                if (TryStart(upcoming, now))
                    return;
            }

            _ducker.FadeTo(1, _restoreFade, now);
        }

        /// <remarks>
        /// Creating the first clip sets up Windows audio, which handles waiting window messages meanwhile: a tick or
        /// <see cref="Enqueue"/> can run in the middle of it. <see cref="_starting"/> keeps them from taking the queue for
        /// idle (the timer stopped, so the first clip stayed silent and the video quiet).
        /// </remarks>
        private bool TryStart(Upcoming upcoming, DateTimeOffset now)
        {
            var (cue, effective, _) = upcoming;
            _starting = true;
            try
            {
                var clip = _player.Play(cue.FullPath, ClipSession.InitialVolume(effective, PlayerLevel()));
                if (_disposed)
                {
                    clip.Stop();
                    return true;
                }

                _log.Log($"Audio cue \"{cue.Name}\" plays ({cue.Entry.Event}, {CueTimingText.Describe(cue.Entry)}).");
                _current = new ClipSession(cue, effective, clip, PlayerLevel, now);
                return true;
            }
            catch (Exception ex)
            {
                _log.Log($"Audio cue \"{cue.Name}\" could not be played.", ex);
                return false;
            }
            finally
            {
                _starting = false;
            }
        }

        private double PlayerLevel() => _playerVolume.IsMuted ? 0 : _playerVolume.Volume / 100.0;

        /// <summary>Stops the clip, forgets the waiting ones and gives the video its full sound back.</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _timer.Dispose();
            _pending.Clear();
            _upcoming = null;
            _current?.Stop();
            _current = null;
            _ducker.Reset(_time.GetUtcNow());
        }

        /// <summary>The cue whose clip starts at <see cref="StartAt"/>, while the video's sound goes down for it.</summary>
        private sealed record Upcoming(ActiveCue Cue, EffectiveCue Effective, DateTimeOffset StartAt);
    }
}

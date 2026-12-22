using System;
using System.Threading;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>The video's position moved forward from <see cref="From"/> to <see cref="To"/> while <see cref="Instance"/> played.</summary>
    public readonly record struct PositionStep(object Instance, TimeSpan From, TimeSpan To);

    /// <summary>Follows the position of the video that plays, for cues measured in it.</summary>
    public interface IPositionTimeline : IDisposable
    {
        event EventHandler<PositionStep>? Moved;

        void Start();

        void Stop();
    }

    /// <summary>
    /// Reads <see cref="INowPlayingInfo.Position"/> every <see cref="Interval"/> while started and reports each step forward.
    /// A paused video does not move. A jump of more than <see cref="MaxStep"/> is a seek, not playing: a resumed stream starts
    /// a few seconds earlier, and VLC reports position 0 for a while before it is there, so the way back would otherwise
    /// pass every cue in between.
    /// </summary>
    public sealed class VideoPositionWatch : IPositionTimeline
    {
        public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

        /// <summary>The largest step that counts as playing (a few ticks of <see cref="Interval"/>, with room for a busy UI thread).</summary>
        public static readonly TimeSpan MaxStep = TimeSpan.FromSeconds(5);

        private readonly INowPlayingInfo _playback;
        private readonly ContextTimer _timer;
        private object? _instance;
        private TimeSpan _last;

        public VideoPositionWatch(INowPlayingInfo playback, TimeProvider time)
        {
            var context = SynchronizationContext.Current
                ?? throw new InvalidOperationException("VideoPositionWatch must be created on the UI thread.");
            _playback = playback;
            _timer = new ContextTimer(context, Interval, periodic: true, OnTick, time);
        }

        public event EventHandler<PositionStep>? Moved;

        public bool IsRunning => _timer.IsRunning;

        public void Start()
        {
            if (_timer.IsRunning)
                return;

            _instance = _playback.Current;
            _last = _playback.Position;
            _timer.Start();
        }

        public void Stop() => _timer.Stop();

        private void OnTick()
        {
            var current = _playback.Current;
            var position = _playback.Position;
            if (current == null)
            {
                _instance = null;
                return;
            }

            if (!ReferenceEquals(current, _instance))
            {
                // Another video: it starts at the beginning.
                _instance = current;
                _last = TimeSpan.Zero;
            }

            if (position <= _last || position - _last > MaxStep)
            {
                _last = position;
                return;
            }

            var from = _last;
            _last = position;
            Moved?.Invoke(this, new PositionStep(current, from, position));
        }

        public void Dispose() => _timer.Dispose();
    }
}

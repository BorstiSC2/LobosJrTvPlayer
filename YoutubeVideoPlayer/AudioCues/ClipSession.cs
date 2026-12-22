using System;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// One clip from start to end: fades it in, fades it out before its end (once its length is known), and follows the
    /// player's volume while it plays. Pure: <see cref="Tick"/> is called with the time.
    /// </summary>
    public sealed class ClipSession
    {
        /// <summary>A clip that still has not begun after this is given up, so it cannot keep the video's sound down.</summary>
        public static readonly TimeSpan StartTimeLimit = TimeSpan.FromSeconds(10);

        private readonly IClip _clip;
        private readonly EffectiveCue _cue;
        private readonly Func<double> _playerLevel;
        private readonly DateTimeOffset _startedAt;
        private VolumeRamp _ramp;
        private bool _fadingOut;
        private bool _done;

        /// <param name="playerLevel">The player's volume as 0 to 1 (0 while muted); used if the cue follows it.</param>
        public ClipSession(ActiveCue cue, EffectiveCue effective, IClip clip, Func<double> playerLevel, DateTimeOffset now)
        {
            Cue = cue;
            _cue = effective;
            _clip = clip;
            _playerLevel = playerLevel;
            _startedAt = now;
            _ramp = effective.FadeIn > TimeSpan.Zero ? new VolumeRamp(0, 1, now, effective.FadeIn) : VolumeRamp.Hold(1, now);
            Apply(now);
        }

        public ActiveCue Cue { get; }

        /// <summary>The volume to start a clip with (0 if it fades in).</summary>
        public static double InitialVolume(EffectiveCue effective, double playerLevel) =>
            effective.FadeIn > TimeSpan.Zero ? 0 : Level(effective, playerLevel);

        /// <summary>Moves the fades on; <c>true</c> once the clip is over (it is stopped and freed then).</summary>
        public bool Tick(DateTimeOffset now)
        {
            if (_done)
                return true;

            var neverStarted = _clip.Time <= TimeSpan.Zero && now - _startedAt > StartTimeLimit;
            if (_clip.IsFinished || neverStarted)
            {
                Stop();
                return true;
            }

            if (!_fadingOut && _cue.FadeOut > TimeSpan.Zero && _clip.Length is { } length)
            {
                var left = length - _clip.Time;
                if (left <= _cue.FadeOut)
                {
                    _fadingOut = true;
                    _ramp = new VolumeRamp(_ramp.ValueAt(now), 0, now, left > TimeSpan.Zero ? left : TimeSpan.Zero);
                }
            }

            Apply(now);
            return false;
        }

        /// <summary>Stops the clip at once (a newer config, closing the app).</summary>
        public void Stop()
        {
            if (_done)
                return;

            _done = true;
            _clip.Stop();
        }

        private void Apply(DateTimeOffset now) => _clip.Volume = _ramp.ValueAt(now) * Level(_cue, _playerLevel());

        private static double Level(EffectiveCue cue, double playerLevel) =>
            cue.Volume * (cue.FollowPlayerVolume ? Math.Clamp(playerLevel, 0, 1) : 1);
    }
}

using System;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>Fades the video's sound (<see cref="IBackgroundVolume"/>) down under the clips and back up after them.</summary>
    /// <remarks>Driven by <see cref="Tick"/> (from <see cref="ClipQueue"/>'s timer); UI thread only.</remarks>
    public sealed class BackgroundDucker
    {
        private readonly IBackgroundVolume _target;
        private VolumeRamp _ramp;

        public BackgroundDucker(IBackgroundVolume target, DateTimeOffset now)
        {
            _target = target;
            _ramp = VolumeRamp.Hold(target.BackgroundFactor, now);
        }

        /// <summary>Fades from where the sound is now to <paramref name="factor"/> (0 to 1) in <paramref name="duration"/>.</summary>
        public void FadeTo(double factor, TimeSpan duration, DateTimeOffset now)
        {
            _ramp = new VolumeRamp(_target.BackgroundFactor, Math.Clamp(factor, 0, 1), now, duration);
            Tick(now);
        }

        /// <summary>Whether the video's sound is louder now than <paramref name="factor"/>, so it would have to go down to it.</summary>
        public bool IsAbove(double factor) => _target.BackgroundFactor > factor + 0.001;

        /// <summary>Whether the current fade is over.</summary>
        public bool IsSettled(DateTimeOffset now) => _ramp.IsDone(now);

        public void Tick(DateTimeOffset now) => _target.BackgroundFactor = _ramp.ValueAt(now);

        /// <summary>Gives the video its full sound back at once (closing the app).</summary>
        public void Reset(DateTimeOffset now)
        {
            _ramp = VolumeRamp.Hold(1, now);
            _target.BackgroundFactor = 1;
        }
    }
}

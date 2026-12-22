using System;

namespace YouTubeVideoPlayer.Playback
{
    /// <summary>
    /// The user's volume and mute choice. It is kept here rather than read back from the <see cref="IMediaPlayer"/>,
    /// because the player may reset both when a new media starts (<see cref="Reapply"/> puts them back).
    /// </summary>
    /// <remarks>
    /// The player gets <see cref="Volume"/> × <see cref="BackgroundFactor"/>: an audio cue lowers the video's sound with the
    /// factor, while the user's choice stays what the control bar shows. Used on the UI thread only, like its owner.
    /// </remarks>
    internal sealed class VolumeState
    {
        private readonly IMediaPlayer _player;
        private int _volume = 100;
        private bool _isMuted;
        private double _backgroundFactor = 1;

        public VolumeState(IMediaPlayer player)
        {
            _player = player;
        }

        /// <summary>The volume from 0 to 100; other values are clamped.</summary>
        public int Volume
        {
            get => _volume;
            set
            {
                var clamped = Math.Clamp(value, 0, 100);
                if (clamped == _volume)
                    return;

                _volume = clamped;
                _player.Volume = PlayerVolume;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool IsMuted
        {
            get => _isMuted;
            set
            {
                if (value == _isMuted)
                    return;

                _isMuted = value;
                _player.Mute = value;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// How much of <see cref="Volume"/> the player gets, 0 to 1 (1 by default); an audio cue lowers it while it plays.
        /// Not the user's choice: <see cref="Changed"/> is not raised.
        /// </summary>
        public double BackgroundFactor
        {
            get => _backgroundFactor;
            set
            {
                var clamped = double.IsNaN(value) ? 1 : Math.Clamp(value, 0, 1);
                if (clamped == _backgroundFactor)
                    return;

                var before = PlayerVolume;
                _backgroundFactor = clamped;
                if (PlayerVolume != before)
                    _player.Volume = PlayerVolume;
            }
        }

        /// <summary>What the player is set to: the user's volume times <see cref="BackgroundFactor"/>.</summary>
        public int PlayerVolume => (int)Math.Round(_volume * _backgroundFactor, MidpointRounding.AwayFromZero);

        /// <summary><see cref="Volume"/> or <see cref="IsMuted"/> changed (not raised by <see cref="Reapply"/> or <see cref="BackgroundFactor"/>).</summary>
        public event EventHandler? Changed;

        public void Adjust(int delta) => Volume = _volume + delta;

        public void ToggleMute() => IsMuted = !_isMuted;

        /// <summary>Sets the user's choice on the player again, which may have reset it for a new media.</summary>
        public void Reapply()
        {
            _player.Volume = PlayerVolume;
            _player.Mute = _isMuted;
        }
    }
}

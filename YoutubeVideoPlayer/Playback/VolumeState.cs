using System;

namespace YouTubeVideoPlayer.Playback
{
    /// <summary>
    /// The user's volume and mute choice. It is kept here rather than read back from the <see cref="IMediaPlayer"/>,
    /// because the player may reset both when a new media starts (<see cref="Reapply"/> puts them back).
    /// </summary>
    /// <remarks>Used on the UI thread only, like its owner.</remarks>
    internal sealed class VolumeState
    {
        private readonly IMediaPlayer _player;
        private int _volume = 100;
        private bool _isMuted;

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
                _player.Volume = clamped;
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

        /// <summary><see cref="Volume"/> or <see cref="IsMuted"/> changed (not raised by <see cref="Reapply"/>).</summary>
        public event EventHandler? Changed;

        public void Adjust(int delta) => Volume = _volume + delta;

        public void ToggleMute() => IsMuted = !_isMuted;

        /// <summary>Sets the user's choice on the player again, which may have reset it for a new media.</summary>
        public void Reapply()
        {
            _player.Volume = _volume;
            _player.Mute = _isMuted;
        }
    }
}

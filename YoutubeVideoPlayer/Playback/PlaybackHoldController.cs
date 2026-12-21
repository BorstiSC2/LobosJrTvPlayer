using System;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Playback
{
    /// <summary>
    /// Keeps track of a hold on the next video (<see cref="IVideoRequests.HoldNextVideo"/>) and of the wait for it once
    /// the held video is over. The player itself (stopping it, ignoring its late events) stays with the
    /// <see cref="PlaybackManager"/>, which asks this class whether to wait and is told when to move on.
    /// </summary>
    /// <remarks>Used on the UI thread only, like its owner.</remarks>
    internal sealed class PlaybackHoldController
    {
        private readonly ILog _log;
        private readonly TimeProvider _time;
        private Hold? _hold;
        private bool _isWaiting;
        private DateTimeOffset _waitingSince;
        private bool _closed;

        public PlaybackHoldController(ILog log, TimeProvider time)
        {
            _log = log;
            _time = time;
        }

        /// <summary>Whether the held video is over and the next one waits for the hold to be released.</summary>
        public bool IsWaiting => _isWaiting;

        /// <summary>While waiting: how much longer the hold is expected to last; <c>null</c> if that is not known (or nothing waits).</summary>
        public TimeSpan? Remaining
        {
            get
            {
                if (!_isWaiting || _hold?.Until is not { } until)
                    return null;

                var remaining = until - _time.GetUtcNow();
                return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
            }
        }

        /// <summary>
        /// Whether the wait has gone on too long: <see cref="PlaybackManager.MaxHoldOverrun"/> past the hold's
        /// <see cref="IPlaybackHold.Until"/>, or <see cref="PlaybackManager.MaxHoldWait"/> without one. A forgotten hold
        /// must not keep the screen black. <c>false</c> while nothing waits.
        /// </summary>
        public bool IsOverdue
        {
            get
            {
                if (!_isWaiting)
                    return false;

                var deadline = _hold?.Until is { } until ? until + PlaybackManager.MaxHoldOverrun : _waitingSince + PlaybackManager.MaxHoldWait;
                return _time.GetUtcNow() > deadline;
            }
        }

        /// <summary><see cref="IsWaiting"/> changed.</summary>
        public event EventHandler? WaitingChanged;

        /// <summary>The hold was released while the next video waited for it: the next video should play now.</summary>
        public event EventHandler? Released;

        /// <summary>
        /// Hands out a hold on the end of <paramref name="video"/>; it replaces any older one. After <see cref="Close"/>
        /// the hold is still returned (callers need one), but it holds nothing.
        /// </summary>
        public IPlaybackHold HoldNextVideo(NowPlaying? video)
        {
            var hold = new Hold(this, video);
            if (!_closed)
            {
                _log.Log($"The video after \"{video?.Title}\" waits until the hold is released.");
                _hold = hold;
            }

            return hold;
        }

        /// <summary>Whether the newest hold belongs to <paramref name="video"/> (the same <see cref="NowPlaying"/> instance), so its end must wait.</summary>
        public bool Holds(NowPlaying? video) => _hold is { } hold && video != null && ReferenceEquals(hold.Video, video);

        /// <summary>Starts the wait for the hold; the owner has stopped the player.</summary>
        public void StartWaiting()
        {
            _waitingSince = _time.GetUtcNow();
            SetWaiting(true);
        }

        /// <summary>Drops the hold and stops waiting for it: an explicit change does not wait.</summary>
        public void End()
        {
            _hold = null;
            SetWaiting(false);
        }

        /// <summary>The owner is being disposed: holds handed out from now on, and releases of older ones, do nothing.</summary>
        public void Close() => _closed = true;

        private void Release(Hold hold)
        {
            if (_closed || !ReferenceEquals(_hold, hold))
                return;

            _hold = null;
            if (_isWaiting)
            {
                _log.Log("The hold was released; playing the next video.");
                Released?.Invoke(this, EventArgs.Empty);
            }
        }

        private void SetWaiting(bool waiting)
        {
            if (_isWaiting == waiting)
                return;

            _isWaiting = waiting;
            WaitingChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>A hold handed out by <see cref="HoldNextVideo"/>; only the newest one counts.</summary>
        private sealed class Hold : IPlaybackHold
        {
            private readonly PlaybackHoldController _owner;

            public Hold(PlaybackHoldController owner, NowPlaying? video)
            {
                _owner = owner;
                Video = video;
            }

            /// <summary>The video whose end is held.</summary>
            public NowPlaying? Video { get; }

            public DateTimeOffset? Until { get; set; }

            public void Release() => _owner.Release(this);
        }
    }
}

using System;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.AudioCues.Sources
{
    /// <summary>
    /// The player's labels in the middle of the video: <see cref="CueEvent.WaitingForVote"/> (the black screen while the
    /// next video waits for a vote) and <see cref="CueEvent.ConnectionLost"/> (a broken stream or <c>!reload</c> being
    /// resumed), each from when it begins to when it is over.
    /// </summary>
    public sealed class PlaybackStatusCueSource : ICueEventSource
    {
        private readonly IPlaybackStatus _playback;
        private readonly TimeProvider _time;
        private object? _waiting;
        private object? _resuming;

        public PlaybackStatusCueSource(IPlaybackStatus playback, TimeProvider time)
        {
            _playback = playback;
            _time = time;
            _playback.StateChanged += OnStateChanged;
        }

        public event EventHandler<CueOccurrence>? Occurred;

        private void OnStateChanged(object? sender, EventArgs e)
        {
            Follow(CueEvent.WaitingForVote, _playback.IsWaitingForHold, ref _waiting);
            Follow(CueEvent.ConnectionLost, _playback.IsResuming, ref _resuming);
        }

        private void Follow(CueEvent cueEvent, bool active, ref object? instance)
        {
            if (active == (instance != null))
                return;

            var now = _time.GetUtcNow();
            if (active)
            {
                instance = new object();
                Occurred?.Invoke(this, new CueOccurrence(cueEvent, CuePhase.Start, instance, now));
            }
            else
            {
                var ended = instance!;
                instance = null;
                Occurred?.Invoke(this, new CueOccurrence(cueEvent, CuePhase.End, ended, now));
            }
        }

        public void Dispose() => _playback.StateChanged -= OnStateChanged;
    }
}

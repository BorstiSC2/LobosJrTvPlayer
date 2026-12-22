using System;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.AudioCues.Sources
{
    /// <summary>
    /// <see cref="CueEvent.Video"/>: a video starts (<see cref="INowPlayingInfo.NowPlayingChanged"/>; a resume or reload keeps
    /// the same video and is not a start) and ends by itself (<see cref="IPlaybackLifecycle.VideoFinished"/>; a skip is not
    /// an end). Times are measured in the video's position. The length is YouTube's: at this moment the player may still
    /// report the length of the video before.
    /// </summary>
    public sealed class VideoCueSource : ICueEventSource
    {
        private readonly IPlaybackLifecycle _playback;
        private readonly TimeProvider _time;

        public VideoCueSource(IPlaybackLifecycle playback, TimeProvider time)
        {
            _playback = playback;
            _time = time;
            _playback.NowPlayingChanged += OnNowPlayingChanged;
            _playback.VideoFinished += OnVideoFinished;
        }

        public event EventHandler<CueOccurrence>? Occurred;

        private void OnNowPlayingChanged(object? sender, NowPlaying video) =>
            Occurred?.Invoke(this, new CueOccurrence(
                CueEvent.Video, CuePhase.Start, video, _time.GetUtcNow(), Length: video.Duration, OnTimeline: true));

        private void OnVideoFinished(object? sender, NowPlaying video) =>
            Occurred?.Invoke(this, new CueOccurrence(CueEvent.Video, CuePhase.End, video, _time.GetUtcNow(), OnTimeline: true));

        public void Dispose()
        {
            _playback.NowPlayingChanged -= OnNowPlayingChanged;
            _playback.VideoFinished -= OnVideoFinished;
        }
    }
}

using System;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Twitch;

namespace YouTubeVideoPlayer.AudioCues.Sources
{
    /// <summary><see cref="CueEvent.PlaylistChanged"/>: the first video of a newly selected playlist started.</summary>
    public sealed class PlaylistChangedCueSource : ICueEventSource
    {
        private readonly PlaylistBeginDetector _detector;
        private readonly TimeProvider _time;

        /// <param name="detector">Owned: disposed with the source.</param>
        public PlaylistChangedCueSource(PlaylistBeginDetector detector, TimeProvider time)
        {
            _detector = detector;
            _time = time;
            _detector.Began += OnBegan;
        }

        public event EventHandler<CueOccurrence>? Occurred;

        private void OnBegan(object? sender, string? title) =>
            Occurred?.Invoke(this, new CueOccurrence(CueEvent.PlaylistChanged, CuePhase.Start, new object(), _time.GetUtcNow()));

        public void Dispose()
        {
            _detector.Began -= OnBegan;
            _detector.Dispose();
        }
    }

    /// <summary><see cref="CueEvent.MainChannelLive"/>: the streamer's main channel went live.</summary>
    public sealed class MainChannelLiveCueSource : ICueEventSource
    {
        private readonly ILiveAlerts _alerts;
        private readonly TimeProvider _time;

        public MainChannelLiveCueSource(ILiveAlerts alerts, TimeProvider time)
        {
            _alerts = alerts;
            _time = time;
            _alerts.WentLive += OnWentLive;
        }

        public event EventHandler<CueOccurrence>? Occurred;

        private void OnWentLive(object? sender, EventArgs e) =>
            Occurred?.Invoke(this, new CueOccurrence(CueEvent.MainChannelLive, CuePhase.Start, new object(), _time.GetUtcNow()));

        public void Dispose() => _alerts.WentLive -= OnWentLive;
    }
}

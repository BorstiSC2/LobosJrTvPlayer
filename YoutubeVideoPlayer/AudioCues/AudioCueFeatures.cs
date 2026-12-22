using System;
using System.Collections.Generic;
using YouTubeVideoPlayer.AudioCues.Sources;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.UI;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// The audio cues, put together and wired to the app: the event sources, the file watch, the scheduler and the clip
    /// queue. Disposing it stops the clips and gives the video its full sound back. Like <see cref="TwitchFeatures"/>, part
    /// of the composition root.
    /// </summary>
    public sealed class AudioCueFeatures : IDisposable
    {
        private readonly List<ICueEventSource> _sources;
        private readonly AudioCueConfigWatcher _config;
        private readonly ClipQueue _queue;
        private readonly VideoPositionWatch _timeline;
        private readonly AudioCueScheduler _scheduler;
        private readonly IClipPlayer _clips;
        private bool _disposed;

        private AudioCueFeatures(
            ILog log, AudioCuePaths paths, IClipPlayer clips, IPlayback playback, IBackgroundVolume background,
            IPlaylistPool playlists, TwitchFeatures? twitch, INowPlayingCardEvents card, TimeProvider time)
        {
            _clips = clips;
            _sources = new List<ICueEventSource>
            {
                new VideoCueSource(playback, time),
                new PlaybackStatusCueSource(playback, time),
                new NowPlayingCardCueSource(card, time),
                new PlaylistChangedCueSource(new PlaylistBeginDetector(playlists, playback), time)
            };

            // The votes and the main channel only exist with the Twitch bot on.
            if (twitch != null)
            {
                _sources.Add(new VoteCueSource(twitch.Votes, time));
                _sources.Add(new VoteCueSource(twitch.VoteSkip, time));
                if (twitch.MainChannel is { } mainChannel)
                    _sources.Add(new MainChannelLiveCueSource(mainChannel, time));
            }

            _config = new AudioCueConfigWatcher(log, new AudioCueFile(log, paths.ConfigFile), paths, time);
            _queue = new ClipQueue(log, clips, background, playback, _config, time);
            _timeline = new VideoPositionWatch(playback, time);
            _scheduler = new AudioCueScheduler(log, _sources, _config, _queue, _timeline, time);
            _config.Start();
        }

        /// <summary>Builds the audio cues; created on the UI thread after the managers and the window.</summary>
        /// <param name="clips">Owned: disposed with the cues (before the LibVLC instance it shares is).</param>
        public static AudioCueFeatures Create(
            ILog log, AudioCuePaths paths, IClipPlayer clips, IPlayback playback, IBackgroundVolume background,
            IPlaylistPool playlists, TwitchFeatures? twitch, INowPlayingCardEvents card, TimeProvider? time = null) =>
            new(log, paths, clips, playback, background, playlists, twitch, card, time ?? TimeProvider.System);

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _scheduler.Dispose();
            _timeline.Dispose();
            _queue.Dispose();
            _config.Dispose();
            foreach (var source in _sources)
                source.Dispose();
            _clips.Dispose();
        }
    }
}

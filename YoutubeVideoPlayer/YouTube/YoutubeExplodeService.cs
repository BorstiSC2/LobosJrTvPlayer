using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using YoutubeExplode;
using YoutubeExplode.Videos;
using YoutubeExplode.Videos.Streams;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.YouTube
{
    /// <summary><see cref="IYouTubeService"/> on top of the YoutubeExplode library (no official API key needed).</summary>
    public sealed class YoutubeExplodeService : IYouTubeService
    {
        private readonly ILog _log;
        private readonly YoutubeClient _yt;
        private readonly StreamSelectionPolicy _policy;

        /// <param name="policy">Which streams to play; <see cref="StreamSelectionPolicy.Default"/> if not given.</param>
        public YoutubeExplodeService(ILog log, YoutubeClient youtubeClient, StreamSelectionPolicy? policy = null)
        {
            _log = log;
            _yt = youtubeClient;
            _policy = policy ?? StreamSelectionPolicy.Default;
        }

        public async Task<YouTubeVideoDetails> GetVideoAsync(string videoIdOrUrl, CancellationToken cancellationToken)
        {
            var video = await _yt.Videos.GetAsync(YouTubeLinks.Video(videoIdOrUrl), cancellationToken);
            return new YouTubeVideoDetails(video.Title ?? string.Empty, video.Duration);
        }

        public async Task<ResolvedVideo> ResolveAsync(string videoIdOrUrl, CancellationToken cancellationToken)
        {
            var url = YouTubeLinks.Video(videoIdOrUrl);

            // Video metadata (to show the title) and the stream manifest do not depend on each other, and each is a
            // round trip to YouTube of a second or more, so both are asked for at the same time.
            var manifestTask = _yt.Videos.Streams.GetManifestAsync(url, cancellationToken).AsTask();

            Video video;
            StreamManifest manifest;
            try
            {
                video = await _yt.Videos.GetAsync(url, cancellationToken);
                manifest = await manifestTask;
            }
            catch
            {
                // The manifest request may still be running; a failure of it must not go unobserved.
                _ = manifestTask.ContinueWith(task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
                throw;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var streams = SelectStreams(_log, manifest, videoIdOrUrl, _policy);
            return new ResolvedVideo(video.Title ?? string.Empty, video.Duration, streams.VideoUrl, streams.AudioUrl);
        }

        public async Task<string> GetPlaylistTitleAsync(string playlistId, CancellationToken cancellationToken)
        {
            var playlist = await _yt.Playlists.GetAsync(playlistId, cancellationToken);
            return playlist.Title;
        }

        public async Task<IReadOnlyList<string>> GetPlaylistVideoIdsAsync(string playlistId, CancellationToken cancellationToken)
        {
            var ids = new List<string>();
            await foreach (var video in _yt.Playlists.GetVideosAsync(playlistId, cancellationToken))
                ids.Add(video.Id.Value);

            return ids;
        }

        internal static SelectedStreams SelectStreams(ILog log, StreamManifest manifest, string videoIdOrUrl, StreamSelectionPolicy? policy = null)
        {
            var candidates = new List<StreamCandidate>();

            try
            {
                candidates.AddRange(manifest.GetVideoOnlyStreams()
                    .Select(s => new StreamCandidate(
                        StreamKind.VideoOnly, s.Url, s.Bitrate.BitsPerSecond, s.VideoCodec, s.VideoQuality.MaxHeight)));
                candidates.AddRange(manifest.GetAudioOnlyStreams()
                    .Select(s => new StreamCandidate(
                        StreamKind.AudioOnly, s.Url, s.Bitrate.BitsPerSecond, s.AudioCodec,
                        AudioLanguage: s.AudioLanguage?.Code, IsDefaultAudio: s.IsAudioLanguageDefault, AudioLanguageName: s.AudioLanguage?.Name)));
            }
            catch (Exception ex)
            {
                // If the API throws for any reason, fall back to the muxed streams below.
                log.Log("Exception occured trying to assign video and audio streams.", ex);
                candidates.Clear();
            }

            candidates.AddRange(manifest.GetMuxedStreams()
                .Select(s => new StreamCandidate(
                    StreamKind.Muxed, s.Url, s.Bitrate.BitsPerSecond, s.VideoCodec, s.VideoQuality.MaxHeight)));

            return StreamSelector.SelectAndLog(log, candidates, videoIdOrUrl, YouTubeBackend.YoutubeExplode.DisplayName(), policy);
        }
    }
}

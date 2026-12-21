using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.YouTube;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>A video a vote offers.</summary>
    public sealed record VoteOption(string VideoId, string Title);

    /// <summary>
    /// Finds the videos a vote for the next video offers: those that could follow the current one (random ones if the
    /// playlist is shuffled, otherwise the next episodes in order), with their titles from YouTube. Videos whose title
    /// cannot be found are replaced by spares.
    /// </summary>
    public sealed class VoteOptionFinder
    {
        /// <summary>How long one title may take; a video that takes longer is left out.</summary>
        public static readonly TimeSpan TitleLookupTimeout = TimeSpan.FromSeconds(10);

        private readonly ILog _log;
        private readonly IVideoSource _videos;
        private readonly IYouTubeService _youtube;
        private readonly int _optionCount;

        public VoteOptionFinder(ILog log, IVideoSource videos, IYouTubeService youtube, int optionCount)
        {
            _log = log;
            _videos = videos;
            _youtube = youtube;
            _optionCount = optionCount;
        }

        /// <param name="currentVideoId">The video that plays now: the options follow it and never include it.</param>
        /// <param name="exclude">A video that must not be offered (the winner that could not be played), or <c>null</c>.</param>
        /// <returns>Up to the option count; fewer if not enough videos could be found.</returns>
        public async Task<List<VoteOption>> FindAsync(string? currentVideoId, string? exclude, CancellationToken cancellationToken)
        {
            // Spares in case some are unavailable; they come in the same order, so the options stay the next ones in line.
            var candidates = _videos.GetNextVideoIds(_optionCount * 3, currentVideoId)
                .Where(id => id != exclude)
                .ToList();
            var options = new List<VoteOption>();

            // A batch only asks for the options that are still missing, so the next one starts right after the
            // candidates this one used (not a fixed number further, which would skip spares).
            var next = 0;
            while (next < candidates.Count && options.Count < _optionCount)
            {
                var batch = candidates.Skip(next).Take(_optionCount - options.Count).ToList();
                next += batch.Count;
                var titles = await Task.WhenAll(batch.Select(id => Task.Run(() => TryGetTitleAsync(id, cancellationToken))));
                cancellationToken.ThrowIfCancellationRequested();

                for (var i = 0; i < batch.Count; i++)
                {
                    if (titles[i] != null)
                        options.Add(new VoteOption(batch[i], titles[i]!));
                }
            }

            return options;
        }

        private async Task<string?> TryGetTitleAsync(string videoId, CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TitleLookupTimeout);
            try
            {
                var video = await _youtube.GetVideoAsync(videoId, timeout.Token);
                return string.IsNullOrWhiteSpace(video.Title) ? null : video.Title;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _log.Log($"Skipping video '{videoId}' for the vote: {ex.Message}");
                return null;
            }
        }
    }
}

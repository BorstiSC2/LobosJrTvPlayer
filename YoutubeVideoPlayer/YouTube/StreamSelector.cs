using System;
using System.Collections.Generic;
using System.Linq;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.YouTube
{
    public enum StreamKind
    {
        VideoOnly,
        AudioOnly,
        Muxed
    }

    /// <summary>One stream offered by YouTube.</summary>
    /// <param name="Codec">The codec string from the manifest (e.g. <c>avc1.640028</c>, <c>vp9</c>, <c>vp9.2</c>, <c>av01.0.12M.10</c>), if known.</param>
    /// <param name="Height">The video height in pixels, if known.</param>
    /// <param name="AudioLanguage">The language code of an audio track (e.g. <c>en-US</c>, <c>de-DE</c>), if the video has several.</param>
    /// <param name="IsDefaultAudio">The audio track is the video's own (original) one, not a dubbed translation; <c>null</c> if unknown.</param>
    /// <param name="AudioLanguageName">The name YouTube gives the audio track (e.g. <c>English (US) original</c>), for the log.</param>
    public sealed record StreamCandidate(
        StreamKind Kind,
        string Url,
        long BitsPerSecond,
        string? Codec = null,
        int? Height = null,
        string? AudioLanguage = null,
        bool? IsDefaultAudio = null,
        string? AudioLanguageName = null)
    {
        /// <summary>A short description for the log, e.g. <c>avc1.640028 1080p 4500 kbit/s</c>.</summary>
        public string Describe() =>
            $"{Codec ?? "unknown codec"}{(Height is { } h ? $" {h}p" : string.Empty)} {BitsPerSecond / 1000} kbit/s"
            + (AudioLanguage != null
                ? $" [{AudioLanguage}{(AudioLanguageName != null ? $" '{AudioLanguageName}'" : string.Empty)}{(IsDefaultAudio == true ? ", original" : string.Empty)}]"
                : string.Empty);
    }

    /// <summary>The streams to play: a video stream plus an optional separate audio stream.</summary>
    public sealed record SelectedStreams(string VideoUrl, string? AudioUrl);

    /// <summary>
    /// What <see cref="StreamSelector"/> prefers. The rules stay the same (see <see cref="StreamSelector.Select"/>); the
    /// limits and preferences are data, so another choice is a new policy instead of a change to the selector.
    /// </summary>
    /// <param name="MaxHeight">The tallest video that is played.</param>
    /// <param name="CodecPreference">
    /// Video codecs from the easiest to decode, each as the prefixes of its codec strings; codecs not listed come last.
    /// </param>
    /// <param name="PreferredAudioLanguages">
    /// Audio languages that are preferred (also with a region, e.g. <c>en-US</c>); see <see cref="StreamSelector.BestAudio"/>.
    /// </param>
    /// <param name="AvoidHdr">HDR video is only used if there is nothing else (VLC 3 cannot tone-map it).</param>
    public sealed record StreamSelectionPolicy(
        int MaxHeight,
        IReadOnlyList<IReadOnlyList<string>> CodecPreference,
        IReadOnlyList<string> PreferredAudioLanguages,
        bool AvoidHdr)
    {
        /// <summary>
        /// Up to 1440p (4K and up are too heavy to decode), H.264 before VP9 before AV1, English audio, no HDR unless there
        /// is nothing else.
        /// </summary>
        public static StreamSelectionPolicy Default { get; } = new(
            StreamSelector.MaxHeight,
            new IReadOnlyList<string>[] { new[] { "avc1" }, new[] { "vp9", "vp09" }, new[] { "av01" } },
            new[] { "en", "eng" },
            AvoidHdr: true);

        /// <summary>0 = easiest to decode; streams without a codec or with one not in the list come after all listed ones.</summary>
        public int CodecRank(string? codec)
        {
            if (codec != null)
            {
                for (var rank = 0; rank < CodecPreference.Count; rank++)
                {
                    if (CodecPreference[rank].Any(prefix => codec.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                        return rank;
                }
            }

            return CodecPreference.Count;
        }

        /// <summary>Whether an audio track's language is one of <see cref="PreferredAudioLanguages"/>, with or without a region.</summary>
        public bool IsPreferredLanguage(string? code) =>
            code != null && PreferredAudioLanguages.Any(language =>
                code.Equals(language, StringComparison.OrdinalIgnoreCase)
                || code.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Chooses which of the offered streams to play, by a <see cref="StreamSelectionPolicy"/>.</summary>
    public static class StreamSelector
    {
        /// <summary>
        /// The tallest video that is played. Bigger streams (4K and up) are not worth the decoding effort.
        /// YouTube only offers H.264 up to 1080p: 1440p comes as VP9 or AV1.
        /// </summary>
        public const int MaxHeight = 1440;

        /// <summary>
        /// Prefers a video-only stream together with an audio-only stream (played as VLC input slave); see
        /// <see cref="BestAudio"/> for the audio. The video-only stream is chosen like this:
        /// <list type="number">
        /// <item>HDR streams (VP9 profile 2, 10-bit AV1) are only used if there is nothing else: VLC 3 cannot tone-map
        /// them and shows washed-out colours.</item>
        /// <item>The tallest picture up to <see cref="MaxHeight"/> wins (a stream without a known height counts as the
        /// lowest). If everything is taller, the lowest of those is taken.</item>
        /// <item>At that height the codec that is easiest to decode wins: H.264, then VP9, then 8-bit AV1.</item>
        /// <item>Then the highest bitrate.</item>
        /// </list>
        /// Falls back to the highest-bitrate muxed stream if there is no video-only stream.
        /// </summary>
        /// <exception cref="InvalidOperationException">No playable stream is available.</exception>
        /// <param name="policy">What to prefer; <see cref="StreamSelectionPolicy.Default"/> if not given.</param>
        public static SelectedStreams Select(IEnumerable<StreamCandidate> streams, StreamSelectionPolicy? policy = null)
        {
            var list = streams.ToList();

            var video = BestVideo(list, policy);
            if (video != null)
                return new SelectedStreams(video.Url, BestAudio(list, policy)?.Url);

            var muxed = HighestBitrate(list.Where(s => s.Kind == StreamKind.Muxed))
                ?? throw new InvalidOperationException("No muxed stream found");
            return new SelectedStreams(muxed.Url, null);
        }

        /// <summary><see cref="Select"/>, and the choice written to the log (<see cref="LogSelection"/>).</summary>
        /// <param name="source">The backend that offered the streams, for the log.</param>
        public static SelectedStreams SelectAndLog(
            ILog log, IReadOnlyCollection<StreamCandidate> streams, string videoIdOrUrl, string source, StreamSelectionPolicy? policy = null)
        {
            var selected = Select(streams, policy);
            LogSelection(log, streams, selected, videoIdOrUrl, source);
            return selected;
        }

        /// <summary>
        /// Writes codec, resolution and audio track of the chosen streams to the log, e.g. <c>Streams for 'id' (yt-dlp):
        /// video avc1.640028 1080p 4500 kbit/s, audio opus 130 kbit/s [en-US, original]</c>. Visual glitches are tied to
        /// the codec and resolution, so this keeps a record of what was played.
        /// </summary>
        public static void LogSelection(ILog log, IReadOnlyCollection<StreamCandidate> streams, SelectedStreams selected, string videoIdOrUrl, string source)
        {
            var video = streams.FirstOrDefault(c => c.Url == selected.VideoUrl);
            var audio = selected.AudioUrl == null ? null : streams.FirstOrDefault(c => c.Url == selected.AudioUrl);
            log.Log($"Streams for '{videoIdOrUrl}' ({source}): video {video?.Describe() ?? "?"}"
                + (audio != null ? $", audio {audio.Describe()}" : ", no separate audio"));
        }

        /// <summary>
        /// The audio-only stream <see cref="Select"/> would pick, or <c>null</c> if there is none. Many videos
        /// offer one audio track per language (the original and automatically dubbed translations), and
        /// the dubbed ones often have the higher bitrate. So the language comes first:
        /// <list type="number">
        /// <item>An English track (<c>en</c>, <c>en-US</c>, ...); the video's original one if there are several.</item>
        /// <item>Otherwise the video's original track, whatever its language.</item>
        /// <item>Without language information (the usual single-track video): all tracks.</item>
        /// </list>
        /// Within that group the highest bitrate wins.
        /// </summary>
        public static StreamCandidate? BestAudio(IReadOnlyCollection<StreamCandidate> streams, StreamSelectionPolicy? policy = null)
        {
            policy ??= StreamSelectionPolicy.Default;
            var audio = streams.Where(s => s.Kind == StreamKind.AudioOnly).ToList();
            if (audio.Count == 0)
                return null;

            var pool = audio.Where(s => policy.IsPreferredLanguage(s.AudioLanguage)).ToList();
            if (pool.Count == 0)
                pool = audio.Where(s => s.IsDefaultAudio == true).ToList();
            if (pool.Count == 0)
                pool = audio;

            return pool
                .OrderByDescending(s => s.IsDefaultAudio == true)
                .ThenByDescending(s => s.BitsPerSecond)
                .First();
        }

        /// <summary>The video-only stream <see cref="Select"/> would pick, or <c>null</c> if there is none.</summary>
        public static StreamCandidate? BestVideo(IReadOnlyCollection<StreamCandidate> streams, StreamSelectionPolicy? policy = null)
        {
            policy ??= StreamSelectionPolicy.Default;
            var videos = streams.Where(s => s.Kind == StreamKind.VideoOnly).ToList();
            if (videos.Count == 0)
                return null;

            // HDR only as a last resort.
            var pool = policy.AvoidHdr ? videos.Where(s => !IsHdr(s)).ToList() : videos;
            if (pool.Count == 0)
                pool = videos;

            // The tallest picture up to the limit; if everything is taller, the lowest of those.
            var heights = pool.Select(s => s.Height ?? 0).Distinct().ToList();
            var height = heights.Where(h => h <= policy.MaxHeight).DefaultIfEmpty(heights.Min()).Max();

            return pool
                .Where(s => (s.Height ?? 0) == height)
                .OrderBy(s => policy.CodecRank(s.Codec))
                .ThenByDescending(s => s.BitsPerSecond)
                .First();
        }

        /// <summary>VP9 profile 2 ("vp9.2", "vp09.02...") and AV1 with 10 bits ("av01.0.12M.10...") carry HDR.</summary>
        private static bool IsHdr(StreamCandidate stream)
        {
            var codec = stream.Codec;
            if (codec == null)
                return false;

            if (codec.StartsWith("vp9.2", StringComparison.OrdinalIgnoreCase)
                || codec.StartsWith("vp09.02", StringComparison.OrdinalIgnoreCase))
                return true;

            // av01.<profile>.<level><tier>.<bit depth>...
            if (codec.StartsWith("av01", StringComparison.OrdinalIgnoreCase))
            {
                var parts = codec.Split('.');
                return parts.Length > 3 && parts[3] != "08";
            }

            return false;
        }

        private static StreamCandidate? HighestBitrate(IEnumerable<StreamCandidate> streams) =>
            streams.OrderByDescending(s => s.BitsPerSecond).FirstOrDefault();
    }
}

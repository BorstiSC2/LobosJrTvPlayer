using System;
using System.Collections.Generic;
using System.Linq;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// Turns a running vote into what the vote ticker shows. Each <see cref="VoteKind"/> has its style in
    /// <see cref="Styles"/>: a new kind of vote is a new entry there, not another branch.
    /// </summary>
    internal static class VoteTicker
    {
        /// <summary>How each kind of vote is shown.</summary>
        private static readonly IReadOnlyDictionary<VoteKind, ITickerStyle> Styles = new Dictionary<VoteKind, ITickerStyle>
        {
            [VoteKind.NextVideo] = new OptionsStyle(hintSuffix: null),
            [VoteKind.VideoAfterCurrent] = new OptionsStyle(hintSuffix: " for the video after this one"),
            [VoteKind.Skip] = new SkipStyle()
        };

        /// <summary>
        /// Whether the vote has all the ticker shows: its options are known. While a vote for a video still looks up its
        /// options, the ticker is not shown (it would only say "Vote" and get its options a few seconds later). The time left
        /// may follow later (the countdown starts after the options are posted); it is added at the end of the caption.
        /// </summary>
        public static bool IsComplete(VoteDisplay display) => display.Options.Count > 0;

        /// <summary>
        /// A vote for a video: badge "Vote", the time left, the options with number, bar (their share of the votes) and
        /// count, the leader highlighted, and what to type. A skip vote: badge "Skip this video?", the video, <c>!skip</c>
        /// and <c>!stay</c> with bars measured against the votes skipping needs. Only for a vote that
        /// <see cref="IsComplete"/>.
        /// </summary>
        public static TickerContent From(VoteDisplay display)
        {
            var time = display.TimeLeft is { } left ? VoteFormat.TimeLeft(left) : null;
            return Styles[display.Kind].From(display, time);
        }

        private static int MostVotes(VoteDisplay display) => display.Options.Count == 0 ? 0 : display.Options.Max(o => o.Votes);

        /// <summary>How one kind of vote looks on the ticker.</summary>
        private interface ITickerStyle
        {
            TickerContent From(VoteDisplay display, string? time);
        }

        /// <summary>A vote between videos: numbered options, bars as shares of all votes, every leader highlighted.</summary>
        private sealed class OptionsStyle : ITickerStyle
        {
            private readonly string? _hintSuffix;

            /// <param name="hintSuffix">Said after what to type, e.g. which video the vote is about.</param>
            public OptionsStyle(string? hintSuffix) => _hintSuffix = hintSuffix;

            public TickerContent From(VoteDisplay display, string? time)
            {
                var most = MostVotes(display);
                var total = display.Options.Sum(o => o.Votes);
                var options = display.Options
                    .Select(o => new TickerItem(
                        o.Number,
                        o.Title,
                        total == 0 ? 0 : (double)o.Votes / total,
                        o.Votes.ToString(),
                        most > 0 && o.Votes == most))
                    .ToList();
                var hint = $"!vote 1–{display.Options.Count}" + _hintSuffix;
                return new TickerContent(OverlayStyle.VoteGlyph, "Vote", time, null, options, hint, display.Ending);
            }
        }

        /// <summary>
        /// A skip vote: the video it is about, <c>!skip</c> and <c>!stay</c> with bars measured against the votes skipping
        /// needs; only a sole leader is highlighted (a tie highlights neither).
        /// </summary>
        private sealed class SkipStyle : ITickerStyle
        {
            public TickerContent From(VoteDisplay display, string? time)
            {
                var most = MostVotes(display);
                var required = Math.Max(1, display.Required ?? 1);
                var items = display.Options
                    .Select(o => new TickerItem(
                        null,
                        o.Title,
                        Math.Min(1.0, (double)o.Votes / required),
                        o.Command == "!skip" ? $"{o.Votes} of {required}" : $"{o.Votes}",
                        o.Votes > 0 && o.Votes == most && display.Options.Count(other => other.Votes == most) == 1))
                    .ToList();
                var lead = display.Subject == null ? null : $"\"{display.Subject}\"";
                return new TickerContent(OverlayStyle.SkipGlyph, "Skip this video?", time, lead, items,
                    "Type " + string.Join(" or ", display.Options.Select(o => o.Command)), display.Ending);
            }
        }
    }
}

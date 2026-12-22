using System;
using System.Collections.Generic;
using System.Linq;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>What an event offers to the cues that follow it.</summary>
    /// <param name="Event">The event.</param>
    /// <param name="DisplayName">Its name in the editor.</param>
    /// <param name="Description">One sentence for the editor: when it starts and ends.</param>
    /// <param name="Anchors">The anchors a cue of this event may use (a point event only has <see cref="CueAnchor.Start"/>).</param>
    /// <param name="KnowsLength">
    /// Its length is known when it starts, so a time before its end (<see cref="CueAnchor.End"/> with a negative offset)
    /// and <see cref="CueAnchor.Percent"/> can be planned.
    /// </param>
    /// <param name="HasOutcome">It ends with a result a cue can wait for (<see cref="AudioCueEntry.Outcome"/>).</param>
    /// <param name="NeedsTwitch">It only happens with the Twitch bot on.</param>
    public sealed record CueEventInfo(
        CueEvent Event,
        string DisplayName,
        string Description,
        IReadOnlyList<CueAnchor> Anchors,
        bool KnowsLength,
        bool HasOutcome = false,
        bool NeedsTwitch = false)
    {
        public bool Supports(CueAnchor anchor) => Anchors.Contains(anchor);

        /// <summary>A point in time without a length: only <see cref="CueAnchor.Start"/>.</summary>
        public bool IsPoint => Anchors.Count == 1;
    }

    /// <summary>
    /// One row per <see cref="CueEvent"/>: the validator, the editor's choices and the docs read it. A new event is a row
    /// here plus the source in the player that raises it.
    /// </summary>
    public static class CueEventCatalog
    {
        private static readonly CueAnchor[] Spans = { CueAnchor.Start, CueAnchor.End, CueAnchor.Percent };
        private static readonly CueAnchor[] StartEnd = { CueAnchor.Start, CueAnchor.End };
        private static readonly CueAnchor[] Point = { CueAnchor.Start };

        public static IReadOnlyList<CueEventInfo> All { get; } = new[]
        {
            new CueEventInfo(CueEvent.Video, "Video",
                "A video plays: from its start to its natural end (a skipped video never reaches its end). Times are measured in the video, so pausing pauses them.",
                Spans, KnowsLength: true),
            new CueEventInfo(CueEvent.NextVideoVote, "Vote for the next video",
                "A chat vote whose winner plays at once (!forcevoteskip, the vote after a won !voteskip, a revote): from the start of its countdown to its result.",
                Spans, KnowsLength: true, NeedsTwitch: true),
            new CueEventInfo(CueEvent.AutoVote, "Autovote",
                "The automatic vote for the video after the current one: from the start of its countdown to its result.",
                Spans, KnowsLength: true, NeedsTwitch: true),
            new CueEventInfo(CueEvent.SkipVote, "Skip vote",
                "A !voteskip vote about the current video: from its start to its result (passed: the video is skipped; failed: it stays).",
                Spans, KnowsLength: true, HasOutcome: true, NeedsTwitch: true),
            new CueEventInfo(CueEvent.NowPlayingCard, "\"Now playing\" card",
                "The card with the video's title at the bottom left: from when it appears to when it goes away.",
                StartEnd, KnowsLength: false),
            new CueEventInfo(CueEvent.WaitingForVote, "Waiting for a vote",
                "The black screen while the next video waits for a vote to finish: from when it begins to when the vote is over.",
                StartEnd, KnowsLength: false),
            new CueEventInfo(CueEvent.ConnectionLost, "Connection lost / reload",
                "A video whose stream broke off (or !reload) is looked up again: from the \"Connection lost\" label to when it plays on.",
                StartEnd, KnowsLength: false),
            new CueEventInfo(CueEvent.PlaylistChanged, "New playlist",
                "The first video of a newly selected playlist starts (an automatic swap, !skipplaylist or the playlist dialog).",
                Point, KnowsLength: false),
            new CueEventInfo(CueEvent.MainChannelLive, "Main channel live",
                "The streamer's main channel went live (the moment the VOD chat is told).",
                Point, KnowsLength: false, NeedsTwitch: true)
        };

        private static readonly Dictionary<CueEvent, CueEventInfo> ByEvent = All.ToDictionary(e => e.Event);

        public static CueEventInfo Get(CueEvent cueEvent) =>
            ByEvent.TryGetValue(cueEvent, out var info)
                ? info
                : throw new ArgumentOutOfRangeException(nameof(cueEvent), cueEvent, "The event is not in the catalog.");

        public static bool TryGet(CueEvent cueEvent, out CueEventInfo info) => ByEvent.TryGetValue(cueEvent, out info!);
    }
}

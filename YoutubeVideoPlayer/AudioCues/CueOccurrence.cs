using System;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>What happened to an event.</summary>
    public enum CuePhase
    {
        /// <summary>It started (a point event only has this).</summary>
        Start,

        /// <summary>It ended as it should (a video's natural end, a vote's result, the card gone).</summary>
        End,

        /// <summary>It ended without its end: nothing more of it plays (a cancelled vote).</summary>
        Cancelled
    }

    /// <summary>One moment of one event, as a source reports it.</summary>
    /// <param name="Instance">Which run of the event (a video, one vote, one showing of the card): a cue plays once per instance.</param>
    /// <param name="Time">When it happened, on the scheduler's clock.</param>
    /// <param name="Length">At the start: how long it lasts, if known (a video's length, a vote's countdown).</param>
    /// <param name="EndsAt">At the start: when it ends, if known in advance (a vote).</param>
    /// <param name="Outcome">At the end: the result (a skip vote: passed or failed).</param>
    /// <param name="OnTimeline">Times are measured in the video's position, not on the clock (pausing pauses them).</param>
    public sealed record CueOccurrence(
        CueEvent Event,
        CuePhase Phase,
        object Instance,
        DateTimeOffset Time,
        TimeSpan? Length = null,
        DateTimeOffset? EndsAt = null,
        CueOutcome Outcome = CueOutcome.Any,
        bool OnTimeline = false);

    /// <summary>
    /// Reports moments of events in the app to the audio cues. One small class per source; a new event is a new source
    /// (plus its row in <see cref="CueEventCatalog"/>). Raised on the UI thread.
    /// </summary>
    public interface ICueEventSource : IDisposable
    {
        event EventHandler<CueOccurrence>? Occurred;
    }
}

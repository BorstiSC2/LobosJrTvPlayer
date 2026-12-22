using System;
using System.Collections.Generic;

namespace YouTubeVideoPlayer.AudioCues
{
    public enum CuePlanKind
    {
        /// <summary>Nothing to do at this moment of the event.</summary>
        None,

        /// <summary>Play now.</summary>
        Now,

        /// <summary>Play at <see cref="CuePlan.At"/> on the clock.</summary>
        AtTime,

        /// <summary>Play when the video's position passes <see cref="CuePlan.Position"/>.</summary>
        AtPosition
    }

    /// <summary>What a trigger decided for one cue at one moment of its event.</summary>
    public readonly record struct CuePlan(CuePlanKind Kind, DateTimeOffset At = default, TimeSpan Position = default)
    {
        public static CuePlan None => new(CuePlanKind.None);

        public static CuePlan Now => new(CuePlanKind.Now);

        public static CuePlan AtTime(DateTimeOffset at) => new(CuePlanKind.AtTime, At: at);

        public static CuePlan AtPosition(TimeSpan position) =>
            position <= TimeSpan.Zero ? Now : new(CuePlanKind.AtPosition, Position: position);

        /// <summary>A point in the event that is <paramref name="after"/> its start: in the video's position, or on the clock.</summary>
        public static CuePlan After(CueOccurrence start, TimeSpan after) =>
            after <= TimeSpan.Zero ? Now : start.OnTimeline ? AtPosition(after) : AtTime(start.Time + after);
    }

    /// <summary>When a cue with one <see cref="CueAnchor"/> plays, for each moment of its event (a strategy per anchor).</summary>
    public interface ICueTrigger
    {
        CuePlan Plan(ActiveCue cue, CueOccurrence occurrence);
    }

    /// <summary><see cref="CueAnchor.Start"/>: at the start, or the offset after it.</summary>
    public sealed class StartTrigger : ICueTrigger
    {
        public CuePlan Plan(ActiveCue cue, CueOccurrence occurrence) =>
            occurrence.Phase == CuePhase.Start ? CuePlan.After(occurrence, cue.Offset) : CuePlan.None;
    }

    /// <summary>
    /// <see cref="CueAnchor.End"/>: before the end (planned at the start, so only for events whose length is known), at the
    /// end itself, or after it.
    /// </summary>
    public sealed class EndTrigger : ICueTrigger
    {
        public CuePlan Plan(ActiveCue cue, CueOccurrence occurrence)
        {
            var offset = cue.Offset;
            if (occurrence.Phase == CuePhase.End)
            {
                if (offset < TimeSpan.Zero)
                    return CuePlan.None; // planned at the start
                return offset == TimeSpan.Zero ? CuePlan.Now : CuePlan.AtTime(occurrence.Time + offset);
            }

            if (occurrence.Phase != CuePhase.Start || offset >= TimeSpan.Zero)
                return CuePlan.None;

            if (occurrence.OnTimeline)
            {
                // Before the video began (a short video): that moment never comes.
                return occurrence.Length is { } length && length + offset > TimeSpan.Zero
                    ? CuePlan.AtPosition(length + offset)
                    : CuePlan.None;
            }

            return occurrence.EndsAt is { } endsAt ? CuePlan.AtTime(endsAt + offset) : CuePlan.None;
        }
    }

    /// <summary><see cref="CueAnchor.Percent"/>: at a share of the event's length; 100 % is its end.</summary>
    public sealed class PercentTrigger : ICueTrigger
    {
        public CuePlan Plan(ActiveCue cue, CueOccurrence occurrence)
        {
            var share = Math.Clamp(cue.Entry.Percent ?? 0, 0, 100) / 100.0;
            if (share >= 1)
                return occurrence.Phase == CuePhase.End ? CuePlan.Now : CuePlan.None;

            if (occurrence.Phase != CuePhase.Start)
                return CuePlan.None;

            if (share <= 0)
                return CuePlan.Now;

            return occurrence.Length is { } length
                ? CuePlan.After(occurrence, TimeSpan.FromMilliseconds(length.TotalMilliseconds * share))
                : CuePlan.None;
        }
    }

    /// <summary>The trigger of each anchor (a new anchor is a new trigger and a row here).</summary>
    public static class CueTriggerFactory
    {
        private static readonly Dictionary<CueAnchor, ICueTrigger> Triggers = new()
        {
            [CueAnchor.Start] = new StartTrigger(),
            [CueAnchor.End] = new EndTrigger(),
            [CueAnchor.Percent] = new PercentTrigger()
        };

        public static ICueTrigger For(CueAnchor anchor) =>
            Triggers.TryGetValue(anchor, out var trigger)
                ? trigger
                : throw new ArgumentOutOfRangeException(nameof(anchor), anchor, "No trigger for this anchor.");
    }
}

using System.Collections.Generic;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>What happens in the player that an audio cue can follow (<see cref="CueEventCatalog"/> describes each).</summary>
    public enum CueEvent
    {
        Video,
        NextVideoVote,
        AutoVote,
        SkipVote,
        NowPlayingCard,
        WaitingForVote,
        ConnectionLost,
        PlaylistChanged,
        MainChannelLive
    }

    /// <summary>Where within its event a cue's time is measured from.</summary>
    public enum CueAnchor
    {
        /// <summary>From the start of the event (<see cref="AudioCueEntry.Offset"/> 0 or later).</summary>
        Start,

        /// <summary>From its end: a negative offset before it, a positive one after it.</summary>
        End,

        /// <summary>At a share of its length (<see cref="AudioCueEntry.Percent"/>).</summary>
        Percent
    }

    /// <summary>Which result of a vote a cue at its end is for (only votes with a result, see <see cref="CueEventInfo.HasOutcome"/>).</summary>
    public enum CueOutcome
    {
        Any,
        Passed,
        Failed
    }

    /// <summary>The content of <c>audiocues.json</c>.</summary>
    public sealed class AudioCueSettings
    {
        /// <summary>The layout of the file. Raise it (and convert older files) when a setting is renamed or moved.</summary>
        public const int CurrentVersion = 1;

        public int Version { get; set; } = CurrentVersion;

        /// <summary>The master switch: <c>false</c> plays no cue at all.</summary>
        public bool Enabled { get; set; } = true;

        public AudioCueDefaults Defaults { get; set; } = new();

        public List<AudioCueEntry> Cues { get; set; } = new();
    }

    /// <summary>The settings every cue uses unless it sets its own.</summary>
    public sealed class AudioCueDefaults
    {
        /// <summary>The clip's volume, 0 to 100.</summary>
        public int Volume { get; set; } = 100;

        /// <summary>Clips follow the player's volume and mute (the control bar, + / - / M).</summary>
        public bool FollowPlayerVolume { get; set; } = true;

        /// <summary>How long the clip fades in, in milliseconds.</summary>
        public int FadeInMs { get; set; } = 300;

        /// <summary>How long the clip fades out before its end, in milliseconds.</summary>
        public int FadeOutMs { get; set; } = 500;

        /// <summary>The video's sound while a clip plays, in percent of the player's volume; 100 = not lowered.</summary>
        public int BackgroundVolumePercent { get; set; } = 60;

        /// <summary>How long the video's sound takes to go down when a clip starts, in milliseconds.</summary>
        public int BackgroundFadeOutMs { get; set; } = 400;

        /// <summary>How long the video's sound takes to come back after the last clip, in milliseconds.</summary>
        public int BackgroundFadeInMs { get; set; } = 800;

        /// <summary>A clip that had to wait longer than this for others to finish is dropped.</summary>
        public int MaxQueueDelaySeconds { get; set; } = 10;
    }

    /// <summary>One cue: which clip plays when. <c>null</c> in an override means the <see cref="AudioCueDefaults"/> value.</summary>
    public sealed class AudioCueEntry
    {
        /// <summary>Stays the same when the entry is edited, so a running player does not play it twice after a reload.</summary>
        public string? Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public bool Enabled { get; set; } = true;

        public CueEvent Event { get; set; } = CueEvent.Video;

        public CueAnchor Anchor { get; set; } = CueAnchor.Start;

        /// <summary>A signed time like <c>0:30</c> or <c>-5:00</c> (<see cref="CueOffset"/>); for <see cref="CueAnchor.Start"/> and <see cref="CueAnchor.End"/>.</summary>
        public string Offset { get; set; } = "0:00";

        /// <summary>0 to 100, for <see cref="CueAnchor.Percent"/>.</summary>
        public double? Percent { get; set; }

        public CueOutcome Outcome { get; set; } = CueOutcome.Any;

        /// <summary>The audio file: relative to the app folder (<c>AudioCues/fanfare.mp3</c>) or absolute.</summary>
        public string File { get; set; } = string.Empty;

        /// <summary>Cues that are due at the same moment play one after another, the lowest first.</summary>
        public int Order { get; set; }

        public int? Volume { get; set; }

        public int? FadeInMs { get; set; }

        public int? FadeOutMs { get; set; }

        public int? BackgroundVolumePercent { get; set; }

        public int? BackgroundFadeOutMs { get; set; }

        public int? BackgroundFadeInMs { get; set; }

        /// <summary>A copy (the editor's Duplicate); <paramref name="id"/> for the copy.</summary>
        public AudioCueEntry Clone(string? id) => new()
        {
            Id = id,
            Name = Name,
            Enabled = Enabled,
            Event = Event,
            Anchor = Anchor,
            Offset = Offset,
            Percent = Percent,
            Outcome = Outcome,
            File = File,
            Order = Order,
            Volume = Volume,
            FadeInMs = FadeInMs,
            FadeOutMs = FadeOutMs,
            BackgroundVolumePercent = BackgroundVolumePercent,
            BackgroundFadeOutMs = BackgroundFadeOutMs,
            BackgroundFadeInMs = BackgroundFadeInMs
        };
    }
}

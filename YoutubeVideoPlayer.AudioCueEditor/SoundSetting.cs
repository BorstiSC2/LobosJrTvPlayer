using System;
using System.Collections.Generic;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>
    /// A sound setting that has a default and can be overridden per cue. Both the defaults tab and the details of a cue are
    /// built from <see cref="All"/>, so a new one is a row here.
    /// </summary>
    /// <param name="Key">Names its controls (tests find them by it).</param>
    public sealed record SoundSetting(
        string Key,
        string Label,
        int Max,
        int Step,
        Func<AudioCueDefaults, int> GetDefault,
        Action<AudioCueDefaults, int> SetDefault,
        Func<AudioCueEntry, int?> Get,
        Action<AudioCueEntry, int?> Set)
    {
        public static IReadOnlyList<SoundSetting> All { get; } = new[]
        {
            new SoundSetting("volume", "Clip volume (%)", 100, 5,
                d => d.Volume, (d, v) => d.Volume = v, c => c.Volume, (c, v) => c.Volume = v),
            new SoundSetting("fadeIn", "Clip fade-in (ms)", AudioCueValidator.MaxFadeMs, 100,
                d => d.FadeInMs, (d, v) => d.FadeInMs = v, c => c.FadeInMs, (c, v) => c.FadeInMs = v),
            new SoundSetting("fadeOut", "Clip fade-out (ms)", AudioCueValidator.MaxFadeMs, 100,
                d => d.FadeOutMs, (d, v) => d.FadeOutMs = v, c => c.FadeOutMs, (c, v) => c.FadeOutMs = v),
            new SoundSetting("backgroundVolume", "Video volume meanwhile (%)", 100, 5,
                d => d.BackgroundVolumePercent, (d, v) => d.BackgroundVolumePercent = v,
                c => c.BackgroundVolumePercent, (c, v) => c.BackgroundVolumePercent = v),
            new SoundSetting("backgroundFadeOut", "Video fades down in (ms)", AudioCueValidator.MaxFadeMs, 100,
                d => d.BackgroundFadeOutMs, (d, v) => d.BackgroundFadeOutMs = v,
                c => c.BackgroundFadeOutMs, (c, v) => c.BackgroundFadeOutMs = v),
            new SoundSetting("backgroundFadeIn", "Video fades back in (ms)", AudioCueValidator.MaxFadeMs, 100,
                d => d.BackgroundFadeInMs, (d, v) => d.BackgroundFadeInMs = v,
                c => c.BackgroundFadeInMs, (c, v) => c.BackgroundFadeInMs = v)
        };
    }
}

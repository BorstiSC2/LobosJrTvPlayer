using System;
using System.Collections.Generic;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// A sound setting that has a default and can be overridden per cue: its range, its texts and where it is stored. The
    /// validator, the clamping of the defaults and both tabs of the editor work on <see cref="All"/>, so a new one is a
    /// property in <see cref="AudioCueDefaults"/> and <see cref="AudioCueEntry"/>, a row here, and its use through
    /// <see cref="EffectiveCue"/>.
    /// </summary>
    /// <param name="Key">Names its controls in the editor (tests find them by it).</param>
    /// <param name="Name">What a problem text calls it ("The fade-in must be ...").</param>
    /// <param name="Label">What the editor calls it.</param>
    /// <param name="Max">The largest value; the smallest is 0.</param>
    /// <param name="Step">How far the arrows in the editor go.</param>
    public sealed record SoundSetting(
        string Key,
        string Name,
        string Label,
        int Max,
        int Step,
        Func<AudioCueDefaults, int> GetDefault,
        Action<AudioCueDefaults, int> SetDefault,
        Func<AudioCueEntry, int?> Get,
        Action<AudioCueEntry, int?> Set)
    {
        /// <summary>The longest fade or pause, in milliseconds.</summary>
        public const int MaxFadeMs = 60_000;

        public static IReadOnlyList<SoundSetting> All { get; } = new[]
        {
            new SoundSetting("volume", "volume", "Clip volume (%)", 100, 5,
                d => d.Volume, (d, v) => d.Volume = v, c => c.Volume, (c, v) => c.Volume = v),
            new SoundSetting("fadeIn", "fade-in", "Clip fade-in (ms)", MaxFadeMs, 100,
                d => d.FadeInMs, (d, v) => d.FadeInMs = v, c => c.FadeInMs, (c, v) => c.FadeInMs = v),
            new SoundSetting("fadeOut", "fade-out", "Clip fade-out (ms)", MaxFadeMs, 100,
                d => d.FadeOutMs, (d, v) => d.FadeOutMs = v, c => c.FadeOutMs, (c, v) => c.FadeOutMs = v),
            new SoundSetting("backgroundVolume", "background volume", "Video volume meanwhile (%)", 100, 5,
                d => d.BackgroundVolumePercent, (d, v) => d.BackgroundVolumePercent = v,
                c => c.BackgroundVolumePercent, (c, v) => c.BackgroundVolumePercent = v),
            new SoundSetting("backgroundFadeOut", "background fade-out", "Video fades down in (ms)", MaxFadeMs, 100,
                d => d.BackgroundFadeOutMs, (d, v) => d.BackgroundFadeOutMs = v,
                c => c.BackgroundFadeOutMs, (c, v) => c.BackgroundFadeOutMs = v),
            new SoundSetting("clipDelay", "pause before the clip", "Then pause before the clip (ms)", MaxFadeMs, 100,
                d => d.ClipDelayMs, (d, v) => d.ClipDelayMs = v, c => c.ClipDelayMs, (c, v) => c.ClipDelayMs = v),
            new SoundSetting("backgroundFadeIn", "background fade-in", "Video fades back in (ms)", MaxFadeMs, 100,
                d => d.BackgroundFadeInMs, (d, v) => d.BackgroundFadeInMs = v,
                c => c.BackgroundFadeInMs, (c, v) => c.BackgroundFadeInMs = v)
        };
    }
}

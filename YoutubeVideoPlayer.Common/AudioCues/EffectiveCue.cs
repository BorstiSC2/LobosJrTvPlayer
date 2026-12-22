using System;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// A cue's sound settings with the defaults filled in: the one place where an entry's overrides are applied.
    /// </summary>
    /// <param name="Volume">The clip's volume, 0 to 1.</param>
    /// <param name="BackgroundFactor">The video's sound while the clip plays, 0 to 1 of the player's volume.</param>
    /// <param name="ClipDelay">The pause between the end of <paramref name="BackgroundFadeOut"/> and the clip.</param>
    public sealed record EffectiveCue(
        double Volume,
        bool FollowPlayerVolume,
        TimeSpan FadeIn,
        TimeSpan FadeOut,
        double BackgroundFactor,
        TimeSpan BackgroundFadeOut,
        TimeSpan ClipDelay,
        TimeSpan BackgroundFadeIn)
    {
        public static EffectiveCue Resolve(AudioCueEntry entry, AudioCueDefaults defaults) => new(
            Percent(entry.Volume ?? defaults.Volume),
            defaults.FollowPlayerVolume,
            Fade(entry.FadeInMs ?? defaults.FadeInMs),
            Fade(entry.FadeOutMs ?? defaults.FadeOutMs),
            Percent(entry.BackgroundVolumePercent ?? defaults.BackgroundVolumePercent),
            Fade(entry.BackgroundFadeOutMs ?? defaults.BackgroundFadeOutMs),
            Fade(entry.ClipDelayMs ?? defaults.ClipDelayMs),
            Fade(entry.BackgroundFadeInMs ?? defaults.BackgroundFadeInMs));

        private static double Percent(int value) => Math.Clamp(value, 0, 100) / 100.0;

        private static TimeSpan Fade(int milliseconds) =>
            TimeSpan.FromMilliseconds(Math.Clamp(milliseconds, 0, SoundSetting.MaxFadeMs));
    }
}

using System;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>A straight fade from one level to another over a time (levels 0 to 1); a zero duration jumps.</summary>
    public readonly record struct VolumeRamp(double From, double To, DateTimeOffset Start, TimeSpan Duration)
    {
        /// <summary>A level that stays.</summary>
        public static VolumeRamp Hold(double level, DateTimeOffset now) => new(level, level, now, TimeSpan.Zero);

        public DateTimeOffset End => Start + Duration;

        public double ValueAt(DateTimeOffset now)
        {
            if (Duration <= TimeSpan.Zero || now >= End)
                return To;
            if (now <= Start)
                return From;

            var share = (now - Start).TotalMilliseconds / Duration.TotalMilliseconds;
            return From + (To - From) * share;
        }

        public bool IsDone(DateTimeOffset now) => now >= End;
    }
}

using System;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>Plays audio clips (the seam in front of LibVLC: <see cref="VlcClipPlayer"/>; tests pass a fake).</summary>
    public interface IClipPlayer : IDisposable
    {
        /// <summary>Starts playing a file at once.</summary>
        /// <param name="initialVolume">0 to 1: the volume before the first change (0 for a clip that fades in).</param>
        IClip Play(string path, double initialVolume);
    }

    /// <summary>One clip that plays. Read and changed on the UI thread; it is polled, it raises no events.</summary>
    public interface IClip
    {
        /// <summary>0 to 1.</summary>
        double Volume { set; }

        /// <summary>The clip's length; <c>null</c> while it is not known yet.</summary>
        TimeSpan? Length { get; }

        /// <summary>Where the clip is.</summary>
        TimeSpan Time { get; }

        /// <summary>It ended, could not be played, or was stopped.</summary>
        bool IsFinished { get; }

        /// <summary>Stops the clip and frees it; does nothing the second time.</summary>
        void Stop();
    }
}

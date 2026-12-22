using System;
using System.Threading.Tasks;

namespace YouTubeVideoPlayer.Playback
{
    // The roles of the player (all implemented by PlaybackManager). Each user depends on the narrowest one it needs; the
    // shared base INowPlayingInfo keeps the members that every role reads in one place, so the combined interfaces have
    // no ambiguous members.

    /// <summary>What plays now, read-only: the video, its position and the player's state.</summary>
    public interface INowPlayingInfo
    {
        /// <summary>The video currently loaded, or <c>null</c> while nothing has been started.</summary>
        NowPlaying? Current { get; }

        bool IsPlaying { get; }

        TimeSpan Position { get; }

        /// <summary>Length of the current video, or <c>null</c> if unknown.</summary>
        TimeSpan? Length { get; }

        /// <summary>Whether the current video is paused.</summary>
        bool IsPaused { get; }

        /// <summary>Whether the first video is prepared but was not started yet.</summary>
        bool IsStandby { get; }

        /// <summary>Whether the current video has ended and the player waits for a hold (<see cref="IVideoRequests.HoldNextVideo"/>) to be released.</summary>
        bool IsWaitingForHold { get; }

        /// <summary>Where a video that is being resumed or reloaded continues; <c>null</c> while none is.</summary>
        TimeSpan? ResumePosition { get; }

        /// <summary>A new video started playing (it is <see cref="Current"/> now).</summary>
        event EventHandler<NowPlaying>? NowPlayingChanged;
    }

    /// <summary>Starting, stopping and moving on: the Play/Pause/Next controls and their chat commands.</summary>
    public interface IPlaybackTransport : INowPlayingInfo
    {
        /// <summary>Stops the current video immediately and starts the next one (a random one if the playlist is shuffled).</summary>
        Task SkipAsync();

        /// <summary>Plays the next video (also starts the prepared first video while standing by).</summary>
        Task PlayNextAsync();

        /// <summary>Pauses the current video; does nothing without one.</summary>
        void Pause();

        /// <summary>Continues a paused video; does nothing if it is not paused.</summary>
        void Resume();

        /// <summary>
        /// Gets fresh stream links for the current video and continues it a few seconds before where it is (<c>!reload</c>):
        /// a safety measure when picture or sound misbehave. It replies at once; the reload runs in the background.
        /// </summary>
        ReloadResult Reload();
    }

    /// <summary>Asking for specific videos: what the chat votes do with their winners.</summary>
    public interface IVideoRequests : INowPlayingInfo
    {
        /// <summary>Plays a specific video, falling back to the next one if it cannot be played.</summary>
        Task PlayVideoAsync(string videoId);

        /// <summary>
        /// Makes the given video the one that plays after the current video ends (or is skipped), instead
        /// of the regular next one. A later call replaces an earlier one; the current video keeps playing.
        /// </summary>
        void QueueNextVideo(string videoId);

        /// <summary>Whether a video is queued with <see cref="QueueNextVideo"/> and has not been started yet.</summary>
        bool HasQueuedVideo { get; }

        /// <summary>
        /// A video asked for with <see cref="PlayVideoAsync"/> or <see cref="QueueNextVideo"/> (a vote winner) did not play,
        /// and the regular next video plays instead: it could not be looked up, or it stopped by itself (player error,
        /// buffering timeout, broken stream, freeze) before it had played <see cref="PlaybackManager.FailedStartWindow"/>.
        /// The argument is its ID. Raised once the video that plays instead has started (after <see cref="INowPlayingInfo.NowPlayingChanged"/>),
        /// so it is <see cref="INowPlayingInfo.Current"/>. Not raised when an explicit choice replaced the winner (a skip or a playlist switch
        /// while it was looked up, another vote's winner).
        /// </summary>
        event EventHandler<string>? RequestedVideoFailed;

        /// <summary>
        /// Keeps the next video from starting when the current one ends, until the returned hold is released
        /// (a vote about the next video that lasts longer than the current video). Meanwhile the screen is black
        /// and <see cref="INowPlayingInfo.IsWaitingForHold"/> is <c>true</c>. An explicit skip or another video ends the hold.
        /// </summary>
        IPlaybackHold HoldNextVideo();
    }

    /// <summary>The part of the player that chat features need: controlling it and asking for videos.</summary>
    public interface IPlaybackControl : IPlaybackTransport, IVideoRequests
    {
    }

    /// <summary>What the window shows about the player besides the video: loading, buffering, resuming, waiting.</summary>
    public interface IPlaybackStatus : INowPlayingInfo
    {
        /// <summary>
        /// Whether, while standing by, the first video has been looked up, so Play starts it at once (also <c>true</c> if
        /// the lookup failed, so Play is never blocked).
        /// </summary>
        bool IsStandbyReady { get; }

        /// <summary>Whether the stream of the current video broke off and it is being resumed (or reloaded).</summary>
        bool IsResuming { get; }

        /// <summary>Whether the resume that runs was asked for with <see cref="IPlaybackTransport.Reload"/>.</summary>
        bool IsReloading { get; }

        /// <summary>While waiting for a hold: how much longer it is expected to last; <c>null</c> if that is not known.</summary>
        TimeSpan? HoldRemaining { get; }

        /// <summary>A new video is being resolved (shown as "Loading next video...").</summary>
        event EventHandler? LoadingStarted;

        /// <summary><c>true</c> while the player is buffering, <c>false</c> once it is done.</summary>
        event EventHandler<bool>? BufferingChanged;

        /// <summary>Standby, standby ready, pause, the wait for a hold or the resume changed.</summary>
        event EventHandler? StateChanged;
    }

    /// <summary>The player's volume.</summary>
    public interface IVolumeControl
    {
        /// <summary>0 to 100; values outside are clamped.</summary>
        int Volume { get; set; }

        bool IsMuted { get; set; }

        void AdjustVolume(int delta);

        void ToggleMute();

        event EventHandler? VolumeChanged;
    }

    /// <summary>Lowering the video's sound under an audio cue, without changing the user's volume.</summary>
    public interface IBackgroundVolume
    {
        /// <summary>
        /// How much of the user's volume the video gets, 0 to 1 (1 = all of it). The control bar keeps showing the user's
        /// volume, and <see cref="IVolumeControl.VolumeChanged"/> is not raised.
        /// </summary>
        double BackgroundFactor { get; set; }
    }

    /// <summary>The course of the videos, read-only: when one starts and when it has played to its end (the audio cues).</summary>
    public interface IVideoCourse : INowPlayingInfo
    {
        /// <summary>The current video played to its end (not a skip, an error or the watchdog).</summary>
        event EventHandler<NowPlaying>? VideoFinished;
    }

    /// <summary>Starting playback and following its course: what the start-up sequence (<see cref="AppCoordinator"/>) needs.</summary>
    public interface IPlaybackLifecycle : IPlaybackTransport, IVideoCourse
    {
        /// <summary>Prepares the first video without playing it; Play (<see cref="IPlaybackTransport.PlayNextAsync"/>) starts it.</summary>
        void EnterStandby();

        /// <summary>Forgets a queued video, e.g. because the pool it came from was switched.</summary>
        void ClearQueuedVideo();

        /// <summary>The video source returned no video, so playback stopped.</summary>
        event EventHandler? NoVideosAvailable;
    }

    /// <summary>Everything the player offers; what the main window works with.</summary>
    public interface IPlayback : IPlaybackControl, IPlaybackStatus, IVolumeControl, IPlaybackLifecycle
    {
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.Playlists
{
    // The roles of the playlist manager (all implemented by PlaylistManager). Each user depends on the narrowest one it
    // needs; ISelectedPlaylist is their shared base, so the combined IPlaylistManager has no ambiguous members.

    /// <summary>Which playlist plays.</summary>
    public interface ISelectedPlaylist
    {
        /// <summary>The key of the selected playlist, or <c>null</c> if all playlists are combined.</summary>
        string? SelectedKey { get; }

        /// <summary>The title of the playlist that is playing, or <c>null</c> if all playlists are combined.</summary>
        string? PlaylistTitle { get; }
    }

    /// <summary>The videos the player picks from now (the pool of the selection), and changing the selection.</summary>
    public interface IPlaylistPool : ISelectedPlaylist
    {
        int PoolCount { get; }

        /// <summary>A playlist is being loaded.</summary>
        bool IsLoading { get; }

        /// <summary>The library and the selected playlist are loaded (<see cref="InitializeAsync"/> has finished).</summary>
        bool IsInitialized { get; }

        /// <summary>Whether a video is one of those the player picks from now.</summary>
        bool IsInPool(string videoId);

        /// <summary>The set of playable videos changed.</summary>
        event EventHandler<PoolChangedEventArgs>? PoolChanged;

        /// <summary>A playlist was added, removed, renamed or its load state changed.</summary>
        event EventHandler? PlaylistsChanged;

        /// <summary>Loads the library, then the selected playlist; the others continue in the background.</summary>
        Task InitializeAsync();

        /// <summary>
        /// Switches playback to a playlist (or to all playlists when <paramref name="playlistKey"/> is <c>null</c>).
        /// </summary>
        /// <param name="keepCurrentVideo">The current video plays to its end instead of being skipped.</param>
        Task SelectAsync(string? playlistKey, bool keepCurrentVideo = false);
    }

    /// <summary>Editing the list of playlists (the playlist dialog).</summary>
    public interface IPlaylistLibrary : IPlaylistPool
    {
        IReadOnlyList<PlaylistInfo> Playlists { get; }

        bool Contains(string playlistKey);

        /// <summary>Looks up a playlist link on YouTube (used to pre-fill the name when adding a playlist).</summary>
        Task<YouTubePlaylistDetails> GetPlaylistDetailsAsync(string url, CancellationToken cancellationToken);

        /// <summary>Adds a playlist and downloads its video IDs right away.</summary>
        Task<PlaylistInfo> AddAsync(string title, string url);

        void Rename(string playlistKey, string newTitle);

        void Remove(string playlistKey);

        /// <summary>Downloads the playlist from YouTube again and replaces its cache.</summary>
        Task<PlaylistUpdateResult> UpdateAsync(string playlistKey);

        /// <summary>Sets and saves whether a playlist plays in random order.</summary>
        void SetShuffle(string playlistKey, bool shuffle);
    }

    /// <summary>The automatic swap to the next playlist: its settings and where it goes.</summary>
    public interface IPlaylistRotation : IPlaylistPool
    {
        /// <summary>The automatic swap is turned on (it only acts while <see cref="CanAutoSwap"/> is <c>true</c>).</summary>
        bool AutoSwapEnabled { get; }

        /// <summary>How long each playlist plays before the next one takes over.</summary>
        TimeSpan AutoSwapInterval { get; }

        /// <summary>When the playlist or the swap setting last changed; the interval counts from there.</summary>
        DateTimeOffset? LastSwapUtc { get; }

        /// <summary>The automatic swap needs a playlist to swap to: two playlists or more.</summary>
        bool CanAutoSwap { get; }

        /// <summary>When the next automatic swap is due; <c>null</c> while it is off.</summary>
        DateTimeOffset? NextSwapUtc { get; }

        /// <summary>The automatic swap is due and waits for the right moment.</summary>
        bool IsSwapDue { get; }

        /// <summary>The next playlist is a random other one instead of the next one in the list.</summary>
        bool RandomSwapOrder { get; }

        /// <summary>Turns the automatic swap on or off and sets its interval; every change starts the interval over.</summary>
        void SetAutoSwap(bool enabled, TimeSpan interval);

        /// <summary>Sets and saves <see cref="RandomSwapOrder"/>.</summary>
        void SetRandomSwapOrder(bool random);

        /// <summary>The playlists a swap can go to, in list order from the one after the selected playlist.</summary>
        IReadOnlyList<PlaylistInfo> GetSwapCandidates();

        /// <summary>The playlist that comes next, or <c>null</c> if no other playlist can be played.</summary>
        PlaylistInfo? GetNextPlaylist();

        /// <summary>The automatic swap was switched or changed, or its interval started over.</summary>
        event EventHandler? AutoSwapChanged;
    }

    /// <summary>Where an ordered playlist continues: told which videos started and which played to their end.</summary>
    public interface IPlaybackProgress
    {
        void RecordVideoStarted(string videoId);

        void RecordVideoFinished(string videoId);
    }

    /// <summary>Everything the playlist manager offers.</summary>
    public interface IPlaylistManager
        : IPlaylistLibrary, IPlaylistRotation, IPlaybackProgress, IVideoSource, IShuffleControl, IPlaylistSwitch,
          IVideoOrigin
    {
    }
}

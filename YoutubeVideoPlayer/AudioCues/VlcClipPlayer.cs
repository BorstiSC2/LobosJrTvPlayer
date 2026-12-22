using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LibVLCSharp.Shared;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// <see cref="IClipPlayer"/> on LibVLC: every clip gets its own audio-only <see cref="MediaPlayer"/> on the player's
    /// LibVLC instance (which it does not own: dispose this first).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The clips play through <see cref="SeparateVolumeOutput"/>. VLC's default output on Windows sets the volume and mute of
    /// the whole program, not of one player, so lowering the video would lower the clip too, and a clip fading in from 0
    /// would silence the video. Measured on the sound that comes out: with the clips on DirectSound and the video on the
    /// default output, neither changes the other.
    /// </para>
    /// Like <c>VlcMediaPlayer</c>, starting and stopping run on the thread pool, one after the other per clip (libvlc 3's
    /// <c>Stop</c> can block). Volume, time and length are plain libvlc calls, safe from any thread.
    /// </remarks>
    public sealed class VlcClipPlayer : IClipPlayer
    {
        /// <summary>VLC's DirectSound output, which has a volume per player.</summary>
        internal const string SeparateVolumeOutput = "directsound";

        /// <summary>
        /// How far VLC reads a clip ahead, in milliseconds. With its default for files (1 s) a clip shorter than that was
        /// cut off after about 0.1 s: all of it was read before it began, so VLC took it for finished at once, and closing
        /// the DirectSound output drops what it has not played yet (measured on the sound that comes out).
        /// </summary>
        internal const int ReadAheadMs = 50;

        private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(2);

        private readonly ILog _log;
        private readonly LibVLC _libVLC;
        private readonly string? _audioOutput;
        private readonly List<VlcClip> _clips = new();
        private bool _disposed;

        public VlcClipPlayer(ILog log, LibVLC libVLC)
            : this(log, libVLC, SeparateVolumeOutput)
        {
        }

        /// <param name="audioOutput"><c>null</c> keeps the LibVLC instance's own (tests pass one without sound).</param>
        internal VlcClipPlayer(ILog log, LibVLC libVLC, string? audioOutput)
        {
            _log = log;
            _libVLC = libVLC;
            _audioOutput = audioOutput;
        }

        public IClip Play(string path, double initialVolume)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(VlcClipPlayer));

            var clip = new VlcClip(_log, _libVLC, _audioOutput, path, initialVolume);
            lock (_clips)
            {
                _clips.RemoveAll(c => c.IsReleased);
                _clips.Add(clip);
            }

            return clip;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            List<Task> releases = new();
            lock (_clips)
            {
                foreach (var clip in _clips)
                {
                    clip.Stop();
                    releases.Add(clip.Released);
                }
            }

            // The LibVLC instance is disposed right after this: wait for the clips to let go of it, but never hang.
            if (!Task.WaitAll(releases.ToArray(), DisposeTimeout))
                _log.Log("Stopping the audio cues took longer than expected.");
        }

        private sealed class VlcClip : IClip
        {
            private readonly ILog _log;
            private readonly MediaPlayer _player;
            private readonly string _path;
            private readonly object _gate = new();
            private Task _commands;
            private Media? _media;
            private volatile bool _finished;
            private bool _stopped;

            public VlcClip(ILog log, LibVLC libVLC, string? audioOutput, string path, double initialVolume)
            {
                _log = log;
                _path = path;
                _player = new MediaPlayer(libVLC);
                // Before the volume: until then the player has the default output, and would set the video's volume.
                if (audioOutput != null && !_player.SetAudioOutput(audioOutput))
                    _log.Log($"VLC has no audio output '{audioOutput}'; the audio cues share the video's volume.");
                _player.Volume = ToVlc(initialVolume);
                _player.EndReached += (_, __) => _finished = true;
                _player.EncounteredError += (_, __) =>
                {
                    _finished = true;
                    _log.Log($"The audio cue '{_path}' could not be played.");
                };

                _commands = Task.Run(() =>
                {
                    try
                    {
                        _media = new Media(libVLC, path, FromType.FromPath);
                        _media.AddOption(":no-video");
                        _media.AddOption($":file-caching={ReadAheadMs}");
                        if (!_player.Play(_media))
                            throw new InvalidOperationException("LibVLC could not start the clip.");
                    }
                    catch (Exception ex)
                    {
                        _finished = true;
                        _log.Log($"The audio cue '{path}' could not be started.", ex);
                    }
                });
            }

            public double Volume
            {
                set
                {
                    if (!_stopped)
                        _player.Volume = ToVlc(value);
                }
            }

            public TimeSpan? Length => !_stopped && _player.Length > 0 ? TimeSpan.FromMilliseconds(_player.Length) : null;

            public TimeSpan Time => !_stopped && _player.Time > 0 ? TimeSpan.FromMilliseconds(_player.Time) : TimeSpan.Zero;

            public bool IsFinished => _finished || _stopped;

            public bool IsReleased => Released.IsCompleted && _stopped;

            public Task Released
            {
                get
                {
                    lock (_gate)
                        return _commands;
                }
            }

            public void Stop()
            {
                lock (_gate)
                {
                    if (_stopped)
                        return;

                    _stopped = true;
                    _commands = _commands.ContinueWith(_ =>
                    {
                        try
                        {
                            _player.Stop();
                            _media?.Dispose();
                            _player.Dispose();
                        }
                        catch (Exception ex)
                        {
                            _log.Log($"Stopping the audio cue '{_path}' failed.", ex);
                        }
                    }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                }
            }

            private static int ToVlc(double volume) => (int)Math.Round(Math.Clamp(volume, 0, 1) * 100);
        }
    }
}

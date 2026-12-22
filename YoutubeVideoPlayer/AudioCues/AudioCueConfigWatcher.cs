using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>
    /// Follows <c>audiocues.json</c>: reads it at <see cref="Start"/>, then looks every <see cref="CheckInterval"/> whether
    /// the file changed (time and size) and reads it again on the thread pool. A file that cannot be read keeps the last
    /// good cues; a cue with problems (or a missing audio file) is left out and logged.
    /// </summary>
    /// <remarks>Lives on the UI thread; <see cref="Changed"/> is raised there.</remarks>
    public sealed class AudioCueConfigWatcher : ICueConfig, IDisposable
    {
        public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

        private readonly ILog _log;
        private readonly IAudioCueStore _store;
        private readonly AudioCuePaths _paths;
        private readonly ContextTimer _timer;
        private (bool Exists, DateTime Written, long Length) _seen;
        private bool _reading;
        private string? _lastError;
        private bool _disposed;

        public AudioCueConfigWatcher(ILog log, IAudioCueStore store, AudioCuePaths paths, TimeProvider? timeProvider = null)
        {
            _log = log;
            var context = SynchronizationContext.Current
                ?? throw new InvalidOperationException("AudioCueConfigWatcher must be created on the UI thread.");

            _store = store;
            _paths = paths;
            _timer = new ContextTimer(context, CheckInterval, periodic: true,
                () => CheckAsync().FireAndForget(_log, "Reading the audio cues failed."), timeProvider);
        }

        public AudioCueDefaults Defaults { get; private set; } = new();

        public IReadOnlyList<ActiveCue> Cues { get; private set; } = Array.Empty<ActiveCue>();

        public event EventHandler? Changed;

        /// <summary>Reads the file now (so the first video already has its cues), then follows it.</summary>
        public void Start()
        {
            if (_disposed)
                return;

            var existed = File.Exists(_store.Path);
            _seen = Stamp();
            Apply(_store.Load());
            if (!existed)
                _seen = Stamp(); // the file the store has just created
            _timer.Start();
        }

        /// <summary>One check: the timer calls it; tests call it themselves.</summary>
        internal async Task CheckAsync()
        {
            if (_disposed || _reading)
                return;

            var stamp = Stamp();
            if (stamp == _seen)
                return;

            _reading = true;
            try
            {
                var result = await Task.Run(_store.Load);
                if (_disposed)
                    return;

                // The stamp from before the read: a save during the read differs from it and is read on the next check.
                _seen = stamp;
                Apply(result);
                Changed?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                _reading = false;
            }
        }

        private (bool, DateTime, long) Stamp()
        {
            try
            {
                var file = new FileInfo(_store.Path);
                return file.Exists ? (true, file.LastWriteTimeUtc, file.Length) : (false, default, 0);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return _seen; // try again next time
            }
        }

        private void Apply(AudioCueLoadResult result)
        {
            var name = Path.GetFileName(_store.Path);
            if (result.Settings is not { } settings)
            {
                if (result.Error != _lastError)
                    _log.Log($"{name} could not be read; the audio cues stay as they were. {result.Error}");
                _lastError = result.Error;
                return;
            }

            _lastError = null;
            foreach (var problem in result.Problems)
                _log.Log($"{name}: {problem}");
            if (result.IsNewerVersion)
                _log.Log($"{name} was written by a newer version of the app; it is read as far as understood.");

            var active = new List<ActiveCue>();
            var keys = new HashSet<string>();
            for (var i = 0; i < settings.Cues.Count; i++)
            {
                var entry = settings.Cues[i];
                if (!entry.Enabled)
                    continue;

                var label = string.IsNullOrWhiteSpace(entry.Name) ? $"Cue {i + 1}" : $"Cue \"{entry.Name}\"";
                var problems = AudioCueValidator.Validate(entry, _paths);
                if (problems.Count > 0)
                {
                    _log.Log($"{label} is not played: {string.Join(" ", problems)}");
                    continue;
                }

                CueOffset.TryParse(entry.Offset, out var offset);
                var key = string.IsNullOrWhiteSpace(entry.Id) ? $"#{i + 1}" : entry.Id;
                if (!keys.Add(key))
                {
                    // Copied by hand with its ID: both play.
                    key = $"{key}#{i + 1}";
                    keys.Add(key);
                }

                active.Add(new ActiveCue(entry, key, i, offset, _paths.Resolve(entry.File)));
            }

            Defaults = settings.Defaults;
            Cues = settings.Enabled ? active : Array.Empty<ActiveCue>();
            _log.Log(settings.Enabled
                ? $"Audio cues: {active.Count} of {settings.Cues.Count} active."
                : $"Audio cues are switched off in {name}.");
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _timer.Dispose();
        }
    }
}

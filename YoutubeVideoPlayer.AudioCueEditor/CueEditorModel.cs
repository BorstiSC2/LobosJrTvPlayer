using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>
    /// What the editor works on, without any window: the cues, the selected one, the defaults, whether there is something to
    /// save, and what is wrong with each cue. The cues are listed in the order they play when several are due at once.
    /// </summary>
    public sealed class CueEditorModel
    {
        private readonly IAudioCueStore _store;
        private readonly AudioCuePaths _paths;
        private AudioCueSettings _settings = new();
        private (bool Exists, DateTime Written, long Length) _seen;

        public CueEditorModel(IAudioCueStore store, AudioCuePaths paths)
        {
            _store = store;
            _paths = paths;
        }

        public string FilePath => _store.Path;

        public IReadOnlyList<AudioCueEntry> Cues => _settings.Cues;

        public AudioCueDefaults Defaults => _settings.Defaults;

        /// <summary>The master switch: whether the player plays any cue.</summary>
        public bool Enabled => _settings.Enabled;

        /// <summary>The selected cue's place in <see cref="Cues"/>, or -1.</summary>
        public int SelectedIndex { get; private set; } = -1;

        public AudioCueEntry? Selected => SelectedIndex >= 0 ? _settings.Cues[SelectedIndex] : null;

        /// <summary>There are changes that are not saved.</summary>
        public bool IsDirty { get; private set; }

        /// <summary>Why the file must not be written (it could not be read, or a newer app wrote it); <c>null</c> if it may be.</summary>
        public string? ReadOnlyReason { get; private set; }

        /// <summary>Cues of the file that could not be read; saving loses them.</summary>
        public IReadOnlyList<string> LoadProblems { get; private set; } = Array.Empty<string>();

        /// <summary>Anything above changed.</summary>
        public event EventHandler? Changed;

        /// <summary>Reads the file; unsaved changes are lost.</summary>
        public void Load()
        {
            _seen = Stamp();
            var existed = _seen.Exists;
            var result = _store.Load();
            if (!existed)
                _seen = Stamp(); // the file the store has just created

            _settings = result.Settings ?? new AudioCueSettings();
            // Stable: cues with the same number keep their place in the file, like in the player.
            _settings.Cues = _settings.Cues.OrderBy(c => c.Order).ToList();
            GiveIds();
            LoadProblems = result.Problems;
            ReadOnlyReason = result.Settings == null
                ? result.Error
                : result.IsNewerVersion ? "The file was written by a newer version of the app." : null;
            SelectedIndex = _settings.Cues.Count > 0 ? 0 : -1;
            IsDirty = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Whether someone else changed the file since it was read or saved here.</summary>
        public bool HasChangedOnDisk() => Stamp() != _seen;

        /// <summary>Keeps what is here although the file changed on disk: it is not reported again until the next change.</summary>
        public void IgnoreChangeOnDisk() => _seen = Stamp();

        public void Select(int index)
        {
            var valid = index >= 0 && index < _settings.Cues.Count ? index : -1;
            if (valid == SelectedIndex)
                return;

            SelectedIndex = valid;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Adds a cue at the end and selects it.</summary>
        /// <param name="file">The audio file as it is stored; its name becomes the cue's.</param>
        public void Add(string file = "")
        {
            Insert(_settings.Cues.Count, new AudioCueEntry
            {
                Id = NewId(),
                Name = file.Length > 0 ? Path.GetFileNameWithoutExtension(file) : "New cue",
                File = file
            });
        }

        /// <summary>Copies the selected cue below itself and selects the copy.</summary>
        public void Duplicate()
        {
            if (Selected is not { } cue)
                return;

            var copy = cue.Clone(NewId());
            copy.Name = $"{cue.Name} (copy)".Trim();
            Insert(SelectedIndex + 1, copy);
        }

        public void Remove()
        {
            if (Selected == null)
                return;

            _settings.Cues.RemoveAt(SelectedIndex);
            SelectedIndex = Math.Min(SelectedIndex, _settings.Cues.Count - 1);
            OnEdited();
        }

        public bool CanMove(int delta) =>
            Selected != null && SelectedIndex + delta >= 0 && SelectedIndex + delta < _settings.Cues.Count;

        /// <summary>Moves the selected cue up (-1) or down (1).</summary>
        public void Move(int delta)
        {
            if (!CanMove(delta))
                return;

            var cue = _settings.Cues[SelectedIndex];
            _settings.Cues.RemoveAt(SelectedIndex);
            SelectedIndex += delta;
            _settings.Cues.Insert(SelectedIndex, cue);
            OnEdited();
        }

        /// <summary>Changes the selected cue. What no longer fits its event afterwards is put back to the start or any result.</summary>
        public void Edit(Action<AudioCueEntry> change)
        {
            if (Selected is not { } cue)
                return;

            change(cue);
            var info = CueEventCatalog.Get(cue.Event);
            if (!info.Supports(cue.Anchor))
            {
                cue.Anchor = CueAnchor.Start;
                cue.Offset = CueOffset.Format(TimeSpan.Zero);
            }

            if (cue.Anchor == CueAnchor.Percent)
                cue.Percent ??= 50;
            else
                cue.Percent = null;

            if (!info.HasOutcome || cue.Anchor != CueAnchor.End)
                cue.Outcome = CueOutcome.Any;
            OnEdited();
        }

        public void SetCueEnabled(int index, bool enabled)
        {
            if (_settings.Cues[index].Enabled == enabled)
                return;

            _settings.Cues[index].Enabled = enabled;
            OnEdited();
        }

        public void SetEnabled(bool enabled)
        {
            if (_settings.Enabled == enabled)
                return;

            _settings.Enabled = enabled;
            OnEdited();
        }

        public void EditDefaults(Action<AudioCueDefaults> change)
        {
            change(_settings.Defaults);
            AudioCueValidator.Normalize(_settings.Defaults);
            OnEdited();
        }

        /// <summary>What is wrong with a cue; empty if nothing is.</summary>
        public IReadOnlyList<string> Problems(int index) => AudioCueValidator.Validate(_settings.Cues[index], _paths);

        /// <summary>
        /// The switched-on cues with problems: they keep the file from being saved. A switched-off one may be unfinished,
        /// because the player does not look at it.
        /// </summary>
        public IReadOnlyList<int> BlockingCues() =>
            Enumerable.Range(0, _settings.Cues.Count)
                .Where(i => _settings.Cues[i].Enabled && Problems(i).Count > 0)
                .ToList();

        public bool CanSave => ReadOnlyReason == null && BlockingCues().Count == 0;

        /// <summary>Writes the file; the player reads it within a few seconds. Throws if it cannot be written.</summary>
        public void Save()
        {
            if (!CanSave)
                throw new InvalidOperationException("The cues cannot be saved while there are problems.");

            for (var i = 0; i < _settings.Cues.Count; i++)
                _settings.Cues[i].Order = i;

            _store.Save(_settings);
            _seen = Stamp();
            LoadProblems = Array.Empty<string>();
            IsDirty = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Insert(int index, AudioCueEntry cue)
        {
            _settings.Cues.Insert(index, cue);
            SelectedIndex = index;
            OnEdited();
        }

        private void OnEdited()
        {
            IsDirty = true;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Every cue needs its own ID (written by hand, one may lack it or be a copy of another).</summary>
        private void GiveIds()
        {
            var used = new HashSet<string>();
            foreach (var cue in _settings.Cues)
            {
                if (string.IsNullOrWhiteSpace(cue.Id) || !used.Add(cue.Id))
                {
                    cue.Id = NewId();
                    used.Add(cue.Id);
                }
            }
        }

        private static string NewId() => Guid.NewGuid().ToString();

        private (bool, DateTime, long) Stamp()
        {
            try
            {
                var file = new FileInfo(_store.Path);
                return file.Exists ? (true, file.LastWriteTimeUtc, file.Length) : (false, default, 0);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return _seen;
            }
        }
    }
}

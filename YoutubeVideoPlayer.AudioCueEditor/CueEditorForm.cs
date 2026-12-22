using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using YouTubeVideoPlayer.AudioCues;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>
    /// The editor's window: the list of cues with the selected one's details, and a tab with the settings for all cues. Only
    /// a view of the <see cref="CueEditorModel"/>. Audio files are chosen in the file dialog or dropped from Explorer, and
    /// copied into the app's folder by the <see cref="IAudioFileImporter"/>.
    /// </summary>
    public sealed class CueEditorForm : Form
    {
        private const string Caption = "Audio cues";

        private readonly ILog _log;
        private readonly CueEditorModel _model;
        private readonly IAudioFileImporter _importer;
        private readonly IFilePicker _picker;

        private readonly ListView _list;
        private readonly CueDetailsPanel _details;
        private readonly DefaultsPanel _defaults;
        private readonly Button _duplicate;
        private readonly Button _remove;
        private readonly Button _up;
        private readonly Button _down;
        private readonly Button _save;
        private readonly Label _status;
        private bool _refreshing;
        private bool _asking;

        public CueEditorForm(ILog log, CueEditorModel model, IAudioFileImporter importer, IFilePicker picker)
        {
            _log = log;
            _model = model;
            _importer = importer;
            _picker = picker;

            Text = Caption;
            Icon = EditorStyle.LoadIcon() ?? Icon;
            BackColor = EditorStyle.Surface;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            KeyPreview = true;
            ClientSize = new Size(1260, 720);
            MinimumSize = new Size(860, 480);

            _list = new ListView
            {
                Name = "cues",
                Dock = DockStyle.Fill,
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                AllowDrop = true,
                ShowItemToolTips = true,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                SmallImageList = new ImageList { ImageSize = new Size(1, 30) }
            };
            _list.Columns.Add("Name", 160);
            _list.Columns.Add("Event", 175);
            _list.Columns.Add("When", 175);
            _list.Columns.Add("Order", 50);
            _list.Columns.Add("Audio file", 130);
            EditorStyle.UseExplorerTheme(_list);
            _list.SelectedIndexChanged += OnListSelectionChanged;
            _list.ItemChecked += OnItemChecked;

            _duplicate = EditorStyle.CreateButton("duplicate", "Duplicate", (_, _) => _model.Duplicate());
            _remove = EditorStyle.CreateButton("remove", "Remove", (_, _) => _model.Remove());
            _up = EditorStyle.CreateButton("up", "Up", (_, _) => _model.Move(-1));
            _down = EditorStyle.CreateButton("down", "Down", (_, _) => _model.Move(1));
            var buttons = CreateButtonRow(
                EditorStyle.CreateButton("add", "Add...", (_, _) => AddFromPicker()), _duplicate, _remove, _up, _down);

            _details = new CueDetailsPanel(model) { Dock = DockStyle.Fill };
            _details.ChooseFileRequested += (_, _) => ChooseFile();
            _defaults = new DefaultsPanel(model) { Dock = DockStyle.Fill };

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var left = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            left.Controls.Add(_list);
            left.Controls.Add(buttons);
            split.Controls.Add(left, 0, 0);
            split.Controls.Add(_details, 1, 0);

            var tabs = new TabControl { Name = "tabs", Dock = DockStyle.Fill };
            var cuesPage = new TabPage("Cues") { BackColor = EditorStyle.Surface, Padding = new Padding(12) };
            cuesPage.Controls.Add(split);
            var defaultsPage = new TabPage("Settings for all cues") { BackColor = EditorStyle.Surface };
            defaultsPage.Controls.Add(_defaults);
            tabs.TabPages.Add(cuesPage);
            tabs.TabPages.Add(defaultsPage);

            _save = EditorStyle.CreateButton("save", "Save", (_, _) => TrySave());
            EditorStyle.MakePrimary(_save);
            _status = new Label { Name = "status", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText };
            var bottom = CreateButtonRow(_save, _status);

            var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
            content.Controls.Add(tabs);
            content.Controls.Add(bottom);
            Controls.Add(content);

            foreach (Control target in new Control[] { _list, _details })
            {
                target.DragEnter += OnDragEnter;
                target.DragDrop += (sender, e) => OnDrop(DroppedFiles(e.Data), ontoCue: ReferenceEquals(sender, _details));
            }

            _model.Changed += OnModelChanged;
            KeyDown += OnKeyDown;
            FormClosing += OnFormClosing;
            ShowModel();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ShowModel(); // a list only keeps its selection once its window exists
            if (_model.ReadOnlyReason is { } reason)
            {
                ShowMessage($"{Path.GetFileName(_model.FilePath)} cannot be edited:\n\n{reason}", MessageBoxIcon.Warning);
            }
            else if (_model.LoadProblems.Count > 0)
            {
                ShowMessage(
                    "Some cues in the file could not be read. They will be gone from the file when you save:\n\n" +
                    string.Join("\n", _model.LoadProblems), MessageBoxIcon.Warning);
            }
        }

        /// <summary>Back in the editor: the file may have been changed by hand meanwhile.</summary>
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            CheckFileOnDisk();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _model.Changed -= OnModelChanged;
                _list.SmallImageList?.Dispose();
            }

            base.Dispose(disposing);
        }

        internal void CheckFileOnDisk()
        {
            if (_asking || !_model.HasChangedOnDisk())
                return;

            _asking = true; // the message box activates the window again when it closes
            try
            {
                if (_model.IsDirty && MessageBox.Show(this,
                        "The file was changed by another program. Reload it? Your unsaved changes are lost.",
                        Caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    _model.IgnoreChangeOnDisk();
                    return;
                }

                _model.Load();
            }
            finally
            {
                _asking = false;
            }
        }

        /// <summary>Handles files dropped from Explorer: onto the details one replaces the cue's file, otherwise each adds a cue.</summary>
        internal void OnDrop(IReadOnlyList<string> files, bool ontoCue)
        {
            if (ontoCue && files.Count == 1 && _model.Selected != null)
                Import(files, stored => _model.Edit(c => c.File = stored));
            else
                Import(files, _model.Add);
        }

        private void AddFromPicker() => Import(_picker.PickAudioFiles(this, multiple: true), _model.Add);

        private void ChooseFile()
        {
            if (_model.Selected != null)
                Import(_picker.PickAudioFiles(this, multiple: false).Take(1), stored => _model.Edit(c => c.File = stored));
        }

        /// <summary>Copies each file into the app's folder and hands on how it is stored; a failed copy changes nothing.</summary>
        private void Import(IEnumerable<string> files, Action<string> use)
        {
            foreach (var file in files)
            {
                string stored;
                try
                {
                    stored = _importer.Import(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
                {
                    _log.Log($"Copying '{file}' failed.", ex);
                    ShowMessage($"{Path.GetFileName(file)} could not be copied to the {AudioCuePaths.FolderName} folder:\n\n{ex.Message}", MessageBoxIcon.Error);
                    continue;
                }

                use(stored);
            }
        }

        /// <summary><c>false</c> if there are problems or the file cannot be written (the user has been told).</summary>
        private bool TrySave()
        {
            // A number that is still being typed counts.
            _details.CommitEdits();
            _defaults.CommitEdits();

            if (_model.ReadOnlyReason is { } reason)
            {
                ShowMessage($"The cues cannot be saved.\n\n{reason}", MessageBoxIcon.Warning);
                return false;
            }

            var blocking = _model.BlockingCues();
            if (blocking.Count > 0)
            {
                _model.Select(blocking[0]);
                ShowMessage(
                    $"\"{_model.Cues[blocking[0]].Name}\" has a problem. Fix it or switch the cue off to save:\n\n" +
                    string.Join("\n", _model.Problems(blocking[0])), MessageBoxIcon.Warning);
                return false;
            }

            try
            {
                _model.Save();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Log("Saving the audio cues failed.", ex);
                ShowMessage($"The cues could not be saved:\n\n{ex.Message}", MessageBoxIcon.Error);
                return false;
            }
        }

        private void OnFormClosing(object? sender, FormClosingEventArgs e)
        {
            _details.CommitEdits();
            _defaults.CommitEdits();
            if (!_model.IsDirty)
                return;

            var answer = MessageBox.Show(this, "Save the changes?", Caption, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            e.Cancel = answer == DialogResult.Cancel || (answer == DialogResult.Yes && !TrySave());
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyData != (Keys.Control | Keys.S))
                return;

            e.SuppressKeyPress = true;
            if (_model.IsDirty)
                TrySave();
        }

        private void OnListSelectionChanged(object? sender, EventArgs e)
        {
            // Going from one row to another passes through "nothing selected"; the selection stays until the next row.
            if (!_refreshing && _list.SelectedIndices.Count > 0)
                _model.Select(_list.SelectedIndices[0]);
        }

        private void OnItemChecked(object? sender, ItemCheckedEventArgs e)
        {
            // The list also reports the rows it inserts (first unchecked, then checked), so only a state that is still
            // different after the event is the user's.
            if (_refreshing || !IsHandleCreated)
                return;

            var item = e.Item;
            BeginInvoke(() =>
            {
                if (!IsDisposed && item.ListView != null && item.Index < _model.Cues.Count)
                    _model.SetCueEnabled(item.Index, item.Checked);
            });
        }

        private void OnModelChanged(object? sender, EventArgs e) => ShowModel();

        private void ShowModel()
        {
            ShowList();
            _details.ShowModel();
            _defaults.ShowModel();

            _duplicate.Enabled = _remove.Enabled = _model.Selected != null;
            _up.Enabled = _model.CanMove(-1);
            _down.Enabled = _model.CanMove(1);
            _save.Enabled = _model.IsDirty && _model.ReadOnlyReason == null;
            Text = _model.IsDirty ? Caption + " *" : Caption;
            _status.Text = _model.ReadOnlyReason != null ? "The file cannot be edited."
                : _model.IsDirty ? "Unsaved changes."
                : !_model.Enabled ? "Audio cues are switched off (see \"Settings for all cues\")."
                : "Saved. A running player uses the changes within a few seconds.";
        }

        private void ShowList()
        {
            _refreshing = true;
            _list.BeginUpdate();
            try
            {
                while (_list.Items.Count > _model.Cues.Count)
                    _list.Items.RemoveAt(_list.Items.Count - 1);

                for (var i = 0; i < _model.Cues.Count; i++)
                {
                    var cue = _model.Cues[i];
                    var problems = _model.Problems(i);
                    if (i == _list.Items.Count)
                        _list.Items.Add(new ListViewItem(new string[_list.Columns.Count]));

                    var item = _list.Items[i];
                    var cells = new[]
                    {
                        problems.Count > 0 ? "\u26A0 " + cue.Name : cue.Name,
                        CueEventCatalog.Get(cue.Event).DisplayName,
                        CueTimingText.Describe(cue),
                        (i + 1).ToString(),
                        Path.GetFileName(cue.File)
                    };
                    for (var column = 0; column < cells.Length; column++)
                    {
                        if (item.SubItems[column].Text != cells[column])
                            item.SubItems[column].Text = cells[column];
                    }

                    item.ToolTipText = string.Join("\n", problems);
                    item.ForeColor = problems.Count > 0 ? Color.Firebrick : cue.Enabled ? SystemColors.WindowText : SystemColors.GrayText;
                    if (item.Checked != cue.Enabled)
                        item.Checked = cue.Enabled;
                    if (item.Selected != (i == _model.SelectedIndex))
                        item.Selected = i == _model.SelectedIndex;
                }

                if (_model.SelectedIndex >= 0)
                    _list.EnsureVisible(_model.SelectedIndex);
            }
            finally
            {
                _list.EndUpdate();
                _refreshing = false;
            }
        }

        private void ShowMessage(string text, MessageBoxIcon icon) =>
            MessageBox.Show(this, text, Caption, MessageBoxButtons.OK, icon);

        private static void OnDragEnter(object? sender, DragEventArgs e) =>
            e.Effect = DroppedFiles(e.Data).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;

        private static IReadOnlyList<string> DroppedFiles(IDataObject? data) =>
            data?.GetData(DataFormats.FileDrop) is string[] files
                ? files.Where(AudioFileImporter.IsAudioFile).ToList()
                : Array.Empty<string>();

        private static FlowLayoutPanel CreateButtonRow(params Control[] controls)
        {
            var row = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                WrapContents = false,
                Padding = new Padding(0, 10, 0, 0)
            };
            row.Controls.AddRange(controls);
            return row;
        }
    }
}

using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>
    /// The list of cues: one row each with its name, event, time, order and audio file, red with a sign if something is wrong
    /// with it. Selecting a row and its check box go to the model at once.
    /// </summary>
    internal sealed class CueListView : ListView
    {
        private readonly CueEditorModel _model;
        private bool _refreshing;

        public CueListView(CueEditorModel model)
        {
            _model = model;
            Name = "cues";
            View = View.Details;
            CheckBoxes = true;
            FullRowSelect = true;
            MultiSelect = false;
            HideSelection = false;
            AllowDrop = true;
            ShowItemToolTips = true;
            BackColor = Color.White;
            BorderStyle = BorderStyle.FixedSingle;
            SmallImageList = new ImageList { ImageSize = new Size(1, 30) }; // the height of the rows
            Columns.Add("Name", 160);
            Columns.Add("Event", 175);
            Columns.Add("When", 175);
            Columns.Add("Order", 50);
            Columns.Add("Audio file", 130);
            EditorStyle.UseExplorerTheme(this);
            SelectedIndexChanged += OnListSelectionChanged;
            ItemChecked += OnItemChecked;
        }

        /// <summary>Shows the model's cues (not taken for edits); rows and texts that stay the same are left alone.</summary>
        public void ShowModel()
        {
            _refreshing = true;
            BeginUpdate();
            try
            {
                while (Items.Count > _model.Cues.Count)
                    Items.RemoveAt(Items.Count - 1);

                for (var i = 0; i < _model.Cues.Count; i++)
                {
                    var cue = _model.Cues[i];
                    var problems = _model.Problems(i);
                    if (i == Items.Count)
                        Items.Add(new ListViewItem(new string[Columns.Count]));

                    var item = Items[i];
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
                    EnsureVisible(_model.SelectedIndex);
            }
            finally
            {
                EndUpdate();
                _refreshing = false;
            }
        }

        private void OnListSelectionChanged(object? sender, EventArgs e)
        {
            // Going from one row to another passes through "nothing selected"; the selection stays until the next row.
            if (!_refreshing && SelectedIndices.Count > 0)
                _model.Select(SelectedIndices[0]);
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                SmallImageList?.Dispose();

            base.Dispose(disposing);
        }
    }
}

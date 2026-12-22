using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>The selected cue: its name, event, time, audio file and its own sound settings.</summary>
    /// <remarks>What an event offers comes from <see cref="CueEventCatalog"/>; every change goes to the model at once.</remarks>
    internal sealed class CueDetailsPanel : UserControl
    {
        private readonly CueEditorModel _model;
        private readonly TextBox _name;
        private readonly ComboBox _event;
        private readonly Label _eventInfo;
        private readonly ComboBox _anchor;
        private readonly Label _offsetLabel;
        private readonly TextBox _offset;
        private readonly Label _percentLabel;
        private readonly NumericUpDown _percent;
        private readonly Label _outcomeLabel;
        private readonly ComboBox _outcome;
        private readonly Label _timing;
        private readonly TextBox _file;
        private readonly Label _problems;
        private readonly List<(SoundSetting Setting, CheckBox UseDefault, NumericUpDown Box)> _sounds = new();
        private bool _showing;

        public CueDetailsPanel(CueEditorModel model)
        {
            _model = model;
            AutoScroll = true;
            AllowDrop = true;
            Padding = new Padding(16, 0, 8, 0);

            var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _name = new TextBox { Name = "name", Dock = DockStyle.Fill };
            _name.TextChanged += (_, _) => Edit(c => c.Name = _name.Text);
            AddRow(table, EditorStyle.CreateLabel("Name"), _name);

            _event = CreateCombo("event", CueEventCatalog.All.Select(e => new Choice<CueEvent>(e.Event, e.DisplayName)));
            _event.SelectedIndexChanged += (_, _) => Edit(c => c.Event = Selected<CueEvent>(_event));
            AddRow(table, EditorStyle.CreateLabel("Event"), _event);

            _eventInfo = CreateInfoLabel("eventInfo");
            AddRow(table, null, _eventInfo);

            _anchor = CreateCombo("anchor", Array.Empty<Choice<CueAnchor>>());
            _anchor.SelectedIndexChanged += (_, _) => Edit(c => c.Anchor = Selected<CueAnchor>(_anchor));
            AddRow(table, EditorStyle.CreateLabel("When"), _anchor);

            _offsetLabel = EditorStyle.CreateLabel("Offset (0:30, -5:00)");
            _offset = new TextBox { Name = "offset", Width = 90 };
            _offset.TextChanged += (_, _) => Edit(c => c.Offset = _offset.Text);
            AddRow(table, _offsetLabel, _offset);

            _percentLabel = EditorStyle.CreateLabel("Percent");
            _percent = new NumericUpDown { Name = "percent", Maximum = 100, DecimalPlaces = 1, Width = 90 };
            _percent.ValueChanged += (_, _) => Edit(c => c.Percent = (double)_percent.Value);
            AddRow(table, _percentLabel, _percent);

            _outcomeLabel = EditorStyle.CreateLabel("Result");
            _outcome = CreateCombo("outcome", new[]
            {
                new Choice<CueOutcome>(CueOutcome.Any, "Any result"),
                new Choice<CueOutcome>(CueOutcome.Passed, "Only if the vote passed"),
                new Choice<CueOutcome>(CueOutcome.Failed, "Only if the vote failed")
            });
            _outcome.SelectedIndexChanged += (_, _) => Edit(c => c.Outcome = Selected<CueOutcome>(_outcome));
            AddRow(table, _outcomeLabel, _outcome);

            _timing = CreateInfoLabel("timing");
            AddRow(table, null, _timing);

            _file = new TextBox { Name = "file", Dock = DockStyle.Fill, ReadOnly = true };
            var choose = EditorStyle.CreateButton("chooseFile", "Choose file...", (_, _) => ChooseFileRequested?.Invoke(this, EventArgs.Empty));
            choose.Margin = new Padding(3, 0, 0, 8);
            AddRow(table, EditorStyle.CreateLabel("Audio file"), _file);
            AddRow(table, EditorStyle.CreateLabel(string.Empty), choose);

            foreach (var setting in SoundSetting.All)
                AddSound(table, setting);

            _problems = CreateInfoLabel("problems");
            _problems.ForeColor = Color.Firebrick;
            table.Controls.Add(_problems);
            table.SetColumnSpan(_problems, 3);

            Controls.Add(table);
            // Long texts wrap at the width there is.
            Resize += (_, _) => WrapTexts();
        }

        /// <summary>The user wants to choose another audio file for the cue.</summary>
        public event EventHandler? ChooseFileRequested;

        /// <summary>Shows the model's selected cue (it is not taken for an edit).</summary>
        public void ShowModel()
        {
            _showing = true;
            SuspendLayout();
            try
            {
                Enabled = _model.Selected != null;
                var cue = _model.Selected ?? new AudioCueEntry();
                var info = CueEventCatalog.Get(cue.Event);

                Show(_name, cue.Name);
                Select(_event, cue.Event);
                _eventInfo.Text = info.NeedsTwitch ? $"{info.Description} Needs the Twitch bot." : info.Description;

                ShowAnchors(info);
                Select(_anchor, cue.Anchor);
                Show(_offset, cue.Offset);
                _offset.ForeColor = CueOffset.TryParse(cue.Offset, out _) ? SystemColors.WindowText : Color.Firebrick;
                var percent = cue.Percent is { } p && !double.IsNaN(p) ? (decimal)Math.Clamp(p, 0, 100) : 0;
                if (_percent.Value != percent)
                    _percent.Value = percent;
                Select(_outcome, cue.Outcome);

                _percentLabel.Visible = _percent.Visible = cue.Anchor == CueAnchor.Percent;
                _offsetLabel.Visible = _offset.Visible = cue.Anchor != CueAnchor.Percent;
                _outcomeLabel.Visible = _outcome.Visible = info.HasOutcome && cue.Anchor == CueAnchor.End;
                _timing.Text = CueTimingText.Describe(cue);

                Show(_file, cue.File);
                foreach (var (setting, useDefault, box) in _sounds)
                {
                    var own = setting.Get(cue);
                    useDefault.Checked = own == null;
                    box.Enabled = own != null;
                    var value = Math.Clamp(own ?? setting.GetDefault(_model.Defaults), box.Minimum, box.Maximum);
                    if (box.Value != value)
                        box.Value = value;
                }

                _problems.Text = _model.Selected == null ? string.Empty : string.Join(Environment.NewLine, _model.Problems(_model.SelectedIndex));
            }
            finally
            {
                ResumeLayout();
                _showing = false;
            }
        }

        /// <summary>Takes a number that is still being typed (reading the value makes the box parse it).</summary>
        public void CommitEdits()
        {
            _ = _percent.Value;
            foreach (var (_, _, box) in _sounds)
                _ = box.Value;
        }

        private void AddSound(TableLayoutPanel table, SoundSetting setting)
        {
            var box = new NumericUpDown { Name = setting.Key, Maximum = setting.Max, Increment = setting.Step, Width = 90 };
            var useDefault = new CheckBox
            {
                Name = setting.Key + "-default",
                Text = "Use default",
                AutoSize = true,
                Margin = new Padding(8, 5, 0, 0)
            };
            box.ValueChanged += (_, _) =>
            {
                if (!useDefault.Checked)
                    Edit(c => setting.Set(c, (int)box.Value));
            };
            useDefault.CheckedChanged += (_, _) => Edit(c => setting.Set(c, useDefault.Checked ? null : (int)box.Value));
            AddRow(table, EditorStyle.CreateLabel(setting.Label), box, useDefault);
            _sounds.Add((setting, useDefault, box));
        }

        /// <summary>Only the anchors the event has; the list is only rebuilt when they differ (it would close an open list).</summary>
        private void ShowAnchors(CueEventInfo info)
        {
            var choices = info.Anchors.Select(a => new Choice<CueAnchor>(a, a switch
            {
                CueAnchor.Start when info.IsPoint => "When it happens (+ offset)",
                CueAnchor.Start => "Start (+ offset)",
                CueAnchor.End => info.KnowsLength ? "End (+/- offset)" : "End (+ offset)",
                CueAnchor.Percent => "At a percentage of its length",
                _ => a.ToString()
            })).ToArray();
            if (_anchor.Items.Cast<Choice<CueAnchor>>().SequenceEqual(choices))
                return;

            _anchor.Items.Clear();
            _anchor.Items.AddRange(choices);
        }

        private void Edit(Action<AudioCueEntry> change)
        {
            if (!_showing)
                _model.Edit(change);
        }

        private void WrapTexts()
        {
            var width = Math.Max(200, ClientSize.Width - Padding.Horizontal - 24);
            _eventInfo.MaximumSize = _timing.MaximumSize = _problems.MaximumSize = new Size(width, 0);
        }

        private static void Show(TextBox box, string text)
        {
            if (box.Text != text)
                box.Text = text;
        }

        private static void Select<T>(ComboBox box, T value) where T : struct
        {
            var index = box.Items.Cast<Choice<T>>().ToList().FindIndex(c => EqualityComparer<T>.Default.Equals(c.Value, value));
            if (box.SelectedIndex != index)
                box.SelectedIndex = index;
        }

        private static T Selected<T>(ComboBox box) where T : struct => ((Choice<T>)box.SelectedItem!).Value;

        private static ComboBox CreateCombo<T>(string name, IEnumerable<Choice<T>> choices) where T : struct
        {
            var box = new ComboBox { Name = name, DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            box.Items.AddRange(choices.Cast<object>().ToArray());
            return box;
        }

        private static Label CreateInfoLabel(string name) => new()
        {
            Name = name,
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(0, 2, 0, 8)
        };

        private static void AddRow(TableLayoutPanel table, Label? label, Control control, Control? extra = null)
        {
            var row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (label != null)
                table.Controls.Add(label, 0, row);

            // A text without a label takes the whole width.
            table.Controls.Add(control, label == null ? 0 : 1, row);
            if (extra != null)
                table.Controls.Add(extra, 2, row);
            else
                table.SetColumnSpan(control, label == null ? 3 : 2);
        }

        private sealed record Choice<T>(T Value, string Text) where T : struct
        {
            public override string ToString() => Text;
        }
    }
}

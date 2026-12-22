using System;
using System.Collections.Generic;
using System.Windows.Forms;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>The settings for all cues: the master switch and the sound settings a cue uses unless it sets its own.</summary>
    internal sealed class DefaultsPanel : UserControl
    {
        private readonly CueEditorModel _model;
        private readonly CheckBox _enabled;
        private readonly CheckBox _followVolume;
        private readonly NumericUpDown _maxDelay;
        private readonly List<(SoundSetting Setting, NumericUpDown Box)> _sounds = new();
        private bool _showing;

        public DefaultsPanel(CueEditorModel model)
        {
            _model = model;
            AutoScroll = true;
            Padding = new Padding(16);

            var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _enabled = CreateCheckBox("cuesEnabled", "Play audio cues");
            _enabled.CheckedChanged += (_, _) => Apply(() => _model.SetEnabled(_enabled.Checked));
            AddWide(table, _enabled);

            _followVolume = CreateCheckBox("followVolume", "Clips follow the player's volume and mute");
            _followVolume.CheckedChanged += (_, _) => Apply(() => _model.EditDefaults(d => d.FollowPlayerVolume = _followVolume.Checked));
            AddWide(table, _followVolume);

            foreach (var setting in SoundSetting.All)
            {
                var box = new NumericUpDown { Name = "default-" + setting.Key, Maximum = setting.Max, Increment = setting.Step, Width = 90 };
                box.ValueChanged += (_, _) => Apply(() => _model.EditDefaults(d => setting.SetDefault(d, (int)box.Value)));
                table.Controls.Add(EditorStyle.CreateLabel(setting.Label));
                table.Controls.Add(box);
                _sounds.Add((setting, box));
            }

            _maxDelay = new NumericUpDown { Name = "maxQueueDelay", Maximum = AudioCueValidator.MaxQueueDelaySeconds, Width = 90 };
            _maxDelay.ValueChanged += (_, _) => Apply(() => _model.EditDefaults(d => d.MaxQueueDelaySeconds = (int)_maxDelay.Value));
            table.Controls.Add(EditorStyle.CreateLabel("Drop a clip that waited longer than (s)"));
            table.Controls.Add(_maxDelay);

            Controls.Add(table);
        }

        /// <summary>Shows the model's values (they are not taken for edits).</summary>
        public void ShowModel()
        {
            _showing = true;
            try
            {
                _enabled.Checked = _model.Enabled;
                _followVolume.Checked = _model.Defaults.FollowPlayerVolume;
                foreach (var (setting, box) in _sounds)
                    Show(box, setting.GetDefault(_model.Defaults));
                Show(_maxDelay, _model.Defaults.MaxQueueDelaySeconds);
            }
            finally
            {
                _showing = false;
            }
        }

        /// <summary>Takes a number that is still being typed (reading the value makes the box parse it).</summary>
        public void CommitEdits()
        {
            foreach (var (_, box) in _sounds)
                _ = box.Value;
            _ = _maxDelay.Value;
        }

        private void Apply(Action edit)
        {
            if (!_showing)
                edit();
        }

        private static void Show(NumericUpDown box, int value)
        {
            // Only if it differs: a number that is being typed stays as it is.
            var shown = Math.Clamp(value, box.Minimum, box.Maximum);
            if (box.Value != shown)
                box.Value = shown;
        }

        private static CheckBox CreateCheckBox(string name, string text) =>
            new() { Name = name, Text = text, AutoSize = true, Margin = new Padding(0, 4, 0, 8) };

        private static void AddWide(TableLayoutPanel table, Control control)
        {
            table.Controls.Add(control);
            table.SetColumnSpan(control, 2);
        }
    }
}

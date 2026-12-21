using System;
using System.Drawing;
using System.Windows.Forms;
using YouTubeVideoPlayer.Playlists;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// The automatic swap in the playlist dialog, below the list:
    /// [switch] Swap playlists automatically every [7] days [0] hours
    /// [switch] Pick the next playlist at random
    /// and a line that says when and to which playlist. Every change is saved at once; a failed save shows the saved
    /// values again and is reported through <see cref="SaveFailed"/>.
    /// </summary>
    /// <remarks>
    /// Changes are saved also while an action of the dialog runs: disabling the boxes meanwhile would steal the focus on
    /// every arrow click. Values are only assigned when they differ, so a number that is being typed survives a refresh.
    /// </remarks>
    public sealed class AutoSwapPanel : FlowLayoutPanel
    {
        private readonly IPlaylistRotation _rotation;
        private readonly ToggleSwitch _autoSwapSwitch;
        private readonly ToggleSwitch _randomSwapSwitch;
        private readonly NumericUpDown _swapDays;
        private readonly NumericUpDown _swapHours;
        private readonly Label _infoLabel;

        // Set while the controls are filled from the saved setting, which must not be taken for an edit.
        private bool _updating;
        private bool _detached;

        public AutoSwapPanel(IPlaylistRotation rotation)
        {
            _rotation = rotation;
            Dock = DockStyle.Bottom;
            FlowDirection = FlowDirection.TopDown;
            WrapContents = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(0, 10, 0, 0);

            _autoSwapSwitch = new ToggleSwitch
            {
                Name = "autoSwap",
                Text = "Swap playlists automatically every",
                Anchor = AnchorStyles.Left, // centered in the row of the flow panel
                Margin = new Padding(0, 0, 6, 0)
            };
            _swapDays = NewNumberBox(AutoSwapSettings.MaxIntervalHours / 24);
            _swapHours = NewNumberBox(23);
            var swapRow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = Padding.Empty
            };
            swapRow.Controls.AddRange(new Control[] { _autoSwapSwitch, _swapDays, NewInlineLabel("days"), _swapHours, NewInlineLabel("hours") });

            // Also what !skipplaylist goes by, so it is not tied to the automatic swap being on.
            _randomSwapSwitch = new ToggleSwitch
            {
                Name = "randomSwap",
                Text = "Pick the next playlist at random",
                Margin = new Padding(0, 6, 0, 0)
            };

            _infoLabel = new Label
            {
                Name = "autoSwapInfo",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(0, 4, 0, 0)
            };
            Controls.Add(swapRow);
            Controls.Add(_randomSwapSwitch);
            Controls.Add(_infoLabel);
            // A long line wraps instead of being cut off.
            SizeChanged += (_, __) => _infoLabel.MaximumSize = new Size(Math.Max(100, ClientSize.Width), 0);

            _autoSwapSwitch.CheckedChanged += (_, __) => ApplyAutoSwap();
            _swapDays.ValueChanged += (_, __) => ApplyAutoSwap();
            _swapHours.ValueChanged += (_, __) => ApplyAutoSwap();
            _randomSwapSwitch.CheckedChanged += (_, __) => ApplyRandomSwap();
            _rotation.AutoSwapChanged += OnAutoSwapChanged;

            ShowSaved();
        }

        /// <summary>Saving a change failed (the saved values are shown again); the dialog reports it.</summary>
        public event EventHandler<Exception>? SaveFailed;

        /// <summary>Shows the saved setting; the switches can only be used with two playlists or more.</summary>
        public void ShowSaved()
        {
            _updating = true;
            try
            {
                var available = _rotation.CanAutoSwap;
                _autoSwapSwitch.Enabled = available;
                _swapDays.Enabled = available;
                _swapHours.Enabled = available;
                _randomSwapSwitch.Enabled = available;

                if (_autoSwapSwitch.Checked != _rotation.AutoSwapEnabled)
                    _autoSwapSwitch.Checked = _rotation.AutoSwapEnabled;
                if (_randomSwapSwitch.Checked != _rotation.RandomSwapOrder)
                    _randomSwapSwitch.Checked = _rotation.RandomSwapOrder;

                // Only set when different, so a number that is being typed is not replaced by a refresh.
                var (days, hours) = AutoSwapText.Split(_rotation.AutoSwapInterval);
                if (_swapDays.Value != days)
                    _swapDays.Value = days;
                if (_swapHours.Value != hours)
                    _swapHours.Value = hours;
            }
            finally
            {
                _updating = false;
            }

            var (text, isWarning) = AutoSwapText.Describe(_rotation);
            _infoLabel.Text = text;
            _infoLabel.ForeColor = isWarning ? Color.Firebrick : SystemColors.GrayText;
        }

        /// <summary>The number boxes are as wide as their largest value needs in the current font, plus the arrows.</summary>
        public void SizeNumberBoxes()
        {
            foreach (var box in new[] { _swapDays, _swapHours })
            {
                var digits = new string('0', box.Maximum.ToString().Length + 1);
                box.Width = TextRenderer.MeasureText(digits, box.Font).Width + SystemInformation.VerticalScrollBarWidth + 8;
            }
        }

        /// <summary>Stops following the playlist manager (the dialog is closing; the manager lives longer).</summary>
        public void Detach()
        {
            if (_detached)
                return;

            _detached = true;
            _rotation.AutoSwapChanged -= OnAutoSwapChanged;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Detach();

            base.Dispose(disposing);
        }

        private void OnAutoSwapChanged(object? sender, EventArgs e)
        {
            if (!IsDisposed)
                ShowSaved();
        }

        /// <summary>
        /// The switch or the interval was changed: save it (which starts the interval over). Saving is quick and touches
        /// nothing an action in progress uses, so this also works while an update runs.
        /// </summary>
        private void ApplyAutoSwap()
        {
            if (_updating || IsDisposed)
                return;

            // An hour is the shortest interval; setting it applies it through ValueChanged.
            if (AutoSwapText.Interval(_swapDays.Value, _swapHours.Value) is not { } interval)
            {
                _swapHours.Value = 1;
                return;
            }

            Save(() => _rotation.SetAutoSwap(_autoSwapSwitch.Checked, interval));
        }

        /// <summary>The random switch was clicked: save it (it does not start the interval over).</summary>
        private void ApplyRandomSwap()
        {
            if (_updating || IsDisposed)
                return;

            Save(() => _rotation.SetRandomSwapOrder(_randomSwapSwitch.Checked));
        }

        private void Save(Action save)
        {
            try
            {
                save();
            }
            catch (Exception ex)
            {
                ShowSaved(); // show the setting that is really saved
                SaveFailed?.Invoke(this, ex);
            }
        }

        /// <summary>A number box for the swap interval, sized for its largest value by <see cref="SizeNumberBoxes"/>.</summary>
        private static NumericUpDown NewNumberBox(int maximum) => new()
        {
            Minimum = 0,
            Maximum = maximum,
            TextAlign = HorizontalAlignment.Right,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 4, 0)
        };

        private static Label NewInlineLabel(string text) => new()
        {
            Text = text,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 12, 0)
        };
    }
}

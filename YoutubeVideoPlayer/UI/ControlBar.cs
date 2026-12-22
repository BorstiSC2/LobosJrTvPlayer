using System;
using System.Drawing;
using System.Windows.Forms;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// The bar below the video: the Twitch status, the Autovote switch, the Play/Pause, Playlists, Next, Fullscreen and
    /// Borderless buttons (and "YouTube sign-in" when offered), the mute button and the volume slider. It shows what the
    /// player, the bot and the Autovote report, and acts on them; what only the window can do (dialogs, window modes) it
    /// asks for with its events.
    /// </summary>
    public sealed class ControlBar : Panel
    {
        private readonly ILog _log;
        private readonly IPlayback _playback;
        private readonly ITwitchConnection? _twitch;
        private readonly IAutoVoteControl? _autoVote;
        private readonly ToolTip _toolTip = new();
        private readonly Label _twitchStatusLabel;
        private readonly CheckBox _autoVoteCheckBox;
        private readonly Button _playPauseButton;
        private readonly Button _muteButton;
        private readonly TrackBar _volumeSlider;
        private bool _updatingVolumeSlider;
        private bool _detached;

        /// <param name="canSignInToTwitch">The bot signs in through the app: the status label opens the sign-in.</param>
        /// <param name="offersYouTubeSignIn">Adds the "YouTube sign-in" button.</param>
        public ControlBar(
            ILog log,
            IPlayback playback, ITwitchConnection? twitch, IAutoVoteControl? autoVote, bool canSignInToTwitch, bool offersYouTubeSignIn)
        {
            _log = log;
            _playback = playback;
            _twitch = twitch;
            _autoVote = autoVote;
            Dock = DockStyle.Bottom;
            Height = 40;

            // Fill must be added first so it takes the space left between the left and right docked controls.
            _twitchStatusLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0),
                ForeColor = SystemColors.GrayText
            };
            Controls.Add(_twitchStatusLabel);
            if (canSignInToTwitch)
            {
                // With app sign-in, the status doubles as the entry point to (re-)connect the bot.
                _twitchStatusLabel.Cursor = Cursors.Hand;
                _twitchStatusLabel.Click += (_, __) => TwitchSignInRequested?.Invoke(this, EventArgs.Empty);
            }

            // Added before the buttons so it sits between the status text and the buttons.
            _autoVoteCheckBox = new CheckBox
            {
                Text = "Autovote",
                Dock = DockStyle.Right,
                AutoSize = true,
                Padding = new Padding(8, 0, 8, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                Enabled = _autoVote != null
            };
            _autoVoteCheckBox.CheckedChanged += (_, __) =>
            {
                if (_autoVote != null)
                    _autoVote.Enabled = _autoVoteCheckBox.Checked;
            };
            _toolTip.SetToolTip(
                _autoVoteCheckBox,
                _autoVote != null
                    ? $"Starts a chat vote {VoteFormat.Duration(_autoVote.LeadTime)} before the video ends. The winner plays after the current video.\n" +
                      "A video too short for a 2-minute vote is followed by a black screen until the vote is over."
                    : "Needs the Twitch bot (see twitchsettings.json).");
            Controls.Add(_autoVoteCheckBox);

            _playPauseButton = AddButton("Play", (_, __) => TogglePlayPause());
            AddButton("Playlists", (_, __) => PlaylistsRequested?.Invoke(this, EventArgs.Empty));
            AddButton("Next", (_, __) =>
            {
                _log.Log("Next button: skipping the current video.");
                _playback.SkipAsync().FireAndForget(_log, "Skipping via the Next button failed.");
            });
            AddButton("Fullscreen", (_, __) => FullscreenRequested?.Invoke(this, EventArgs.Empty));
            AddButton("Borderless", (_, __) => BorderlessRequested?.Invoke(this, EventArgs.Empty));
            if (offersYouTubeSignIn)
            {
                var signIn = AddButton("YouTube sign-in", (_, __) => YouTubeSignInRequested?.Invoke(this, EventArgs.Empty));
                _toolTip.SetToolTip(signIn, "Signs yt-dlp in to YouTube with a Google account (a spare one is best),\n" +
                                            "for when YouTube asks this connection to confirm it is not a bot.");
            }

            _muteButton = new Button
            {
                Text = "\U0001F50A",
                Dock = DockStyle.Left,
                Width = 40,
                Height = 40,
                Font = new Font(FontFamily.GenericSansSerif, 14)
            };
            _muteButton.Click += (_, __) => _playback.ToggleMute();
            Controls.Add(_muteButton);

            _volumeSlider = new TrackBar
            {
                Dock = DockStyle.Left,
                Width = 120,
                Height = 40,
                Minimum = 0,
                Maximum = 100,
                Value = _playback.Volume,
                AutoSize = false
            };
            _volumeSlider.ValueChanged += (_, __) =>
            {
                if (!_updatingVolumeSlider)
                    _playback.Volume = _volumeSlider.Value;
            };
            Controls.Add(_volumeSlider);

            _playback.StateChanged += OnPlaybackStateChanged;
            _playback.NowPlayingChanged += OnNowPlayingChanged;
            _playback.VolumeChanged += OnVolumeChanged;
            if (_twitch != null)
                _twitch.StateChanged += OnTwitchStateChanged;
            if (_autoVote != null)
                _autoVote.EnabledChanged += OnAutoVoteEnabledChanged;

            UpdateTwitchStatus();
            UpdateMuteButton();
            UpdatePlayPauseButton();
        }

        /// <summary>The Playlists button: the window opens the playlist dialog.</summary>
        public event EventHandler? PlaylistsRequested;

        public event EventHandler? FullscreenRequested;

        public event EventHandler? BorderlessRequested;

        /// <summary>The "YouTube sign-in" button.</summary>
        public event EventHandler? YouTubeSignInRequested;

        /// <summary>A click on the Twitch status while the bot signs in through the app.</summary>
        public event EventHandler? TwitchSignInRequested;

        /// <summary>Stops following the managers (the window is closing; they live longer than it).</summary>
        public void Detach()
        {
            if (_detached)
                return;

            _detached = true;
            _playback.StateChanged -= OnPlaybackStateChanged;
            _playback.NowPlayingChanged -= OnNowPlayingChanged;
            _playback.VolumeChanged -= OnVolumeChanged;
            if (_twitch != null)
                _twitch.StateChanged -= OnTwitchStateChanged;
            if (_autoVote != null)
                _autoVote.EnabledChanged -= OnAutoVoteEnabledChanged;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Detach();
                _toolTip.Dispose();
            }

            base.Dispose(disposing);
        }

        /// <summary>A button at least 100 px wide that grows with its text: a fixed width wrapped and cut off long texts on scaled displays.</summary>
        private Button AddButton(string text, EventHandler onClick)
        {
            var button = new Button
            {
                Text = text,
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowOnly,
                Size = new Size(100, 40),
                MinimumSize = new Size(100, 40)
            };
            button.Click += onClick;
            Controls.Add(button);
            return button;
        }

        private void OnPlaybackStateChanged(object? sender, EventArgs e) => UpdatePlayPauseButton();

        private void OnNowPlayingChanged(object? sender, NowPlaying e) => UpdatePlayPauseButton();

        /// <summary>The Autovote was switched by a chat command: show it in the checkbox.</summary>
        private void OnAutoVoteEnabledChanged(object? sender, EventArgs e)
        {
            if (_autoVote != null)
                _autoVoteCheckBox.Checked = _autoVote.Enabled;
        }

        /// <summary>Starts the prepared first video, pauses the playing video, or continues a paused one.</summary>
        private void TogglePlayPause()
        {
            if (_playback.IsWaitingForHold)
                return; // the next video starts when the vote is over (Next starts it now)

            if (_playback.IsStandby)
            {
                _log.Log("Play button: starting playback.");
                _playback.PlayNextAsync().FireAndForget(_log, "Starting playback via the Play button failed.");
            }
            else if (_playback.IsPaused)
                _playback.Resume();
            else
                _playback.Pause();
        }

        /// <summary>
        /// "Play" while standing by or paused, "Pause" while a video plays. Disabled until there is something to
        /// start or pause: the prepared first video, or a video that has been loaded. Also disabled while the next
        /// video waits for a vote.
        /// </summary>
        private void UpdatePlayPauseButton()
        {
            _playPauseButton.Text = _playback.IsStandby || _playback.IsPaused || _playback.IsWaitingForHold || _playback.Current == null
                ? "Play"
                : "Pause";
            _playPauseButton.Enabled = _playback.IsStandby
                ? _playback.IsStandbyReady
                : _playback.Current != null && !_playback.IsWaitingForHold;
        }

        private void OnVolumeChanged(object? sender, EventArgs e)
        {
            _updatingVolumeSlider = true;
            try
            {
                _volumeSlider.Value = _playback.Volume;
            }
            finally
            {
                _updatingVolumeSlider = false;
            }

            UpdateMuteButton();
        }

        private void UpdateMuteButton()
        {
            _muteButton.Text = MuteSymbol(_playback.IsMuted, _playback.Volume);
            _volumeSlider.Enabled = !_playback.IsMuted;
        }

        /// <summary>The speaker on the mute button: crossed out while muted or at 0, one wave below 50 %, three from there.</summary>
        internal static string MuteSymbol(bool muted, int volume) =>
            muted || volume == 0 ? "\U0001F507"
            : volume < 50 ? "\U0001F509"
            : "\U0001F50A";

        private void OnTwitchStateChanged(object? sender, TwitchConnectionState state) => UpdateTwitchStatus();

        private void UpdateTwitchStatus()
        {
            var (text, needsSignIn) = TwitchStatusText.For(_twitch);
            _twitchStatusLabel.Text = text;
            _twitchStatusLabel.ForeColor = needsSignIn ? Color.Firebrick : SystemColors.GrayText;
        }
    }

    /// <summary>What the control bar says about the Twitch bot.</summary>
    internal static class TwitchStatusText
    {
        /// <summary>The status line, and whether the user has to sign the bot in (shown in red).</summary>
        public static (string Text, bool NeedsSignIn) For(ITwitchConnection? twitch)
        {
            if (twitch == null)
                return ("Twitch: off", false);

            var signInHint = twitch.UsesAppSignIn ? " – click here to sign in" : string.Empty;
            var text = twitch.State switch
            {
                TwitchConnectionState.Connecting => $"Twitch: connecting to #{twitch.VodChannel}...",
                TwitchConnectionState.Connected => $"Twitch: connected to #{twitch.VodChannel} as {twitch.BotLogin}",
                TwitchConnectionState.LoginFailed => twitch.UsesAppSignIn
                    ? "Twitch: login failed" + signInHint
                    : "Twitch: login failed (check the token)",
                TwitchConnectionState.SignInRequired => "Twitch: not signed in" + signInHint,
                TwitchConnectionState.Disconnected => "Twitch: disconnected",
                _ => "Twitch: off"
            };

            var needsSignIn = twitch.UsesAppSignIn
                && twitch.State is TwitchConnectionState.SignInRequired or TwitchConnectionState.LoginFailed;
            return (text, needsSignIn);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using LibVLCSharp.Shared;
using LibVLCSharp.WinForms;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.Twitch.Auth;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>
    /// The main window. Only builds the controls and overlays, shows what the managers report and
    /// forwards buttons and keys to them; the playback logic lives in <see cref="PlaybackManager"/>.
    /// The control bar is its own control (<see cref="ControlBar"/>), and the rules for the bottom left of the video
    /// (strip or card) are in <see cref="BottomLeftOverlay"/>.
    /// </summary>
    public partial class VideoPlayerForm : Form, INowPlayingCardEvents
    {
        private const int VolumeStep = 5;

        private readonly ILog _log;
        private readonly IPlayback _playback;
        private readonly IPlaylistManager _playlists;
        private readonly IAppStartup _coordinator;
        private readonly MediaPlayer? _videoOutput;
        private readonly IDeviceCodeSignIn? _twitchTokens;
        private readonly string _twitchBotName;
        private readonly IReadOnlyList<IVoteDisplay> _voteDisplays;
        private readonly NowPlayingSchedule _nowPlaying;
        private readonly bool _ownsNowPlaying;
        private readonly AvatarSet _avatars;

        private readonly VideoView _videoView;
        private readonly ControlBar _controlBar;
        private readonly TitleStrip _titleStrip;
        private readonly NowPlayingCard _nowPlayingCard;
        private readonly OverlayPill _volumeLabel;
        private readonly OverlayPill _bufferingLabel;
        private readonly OverlayPill _waitingLabel;
        private readonly OverlayPill _resumeLabel;
        private readonly WindowModeController _windowModes;
        private readonly AspectRatioLock _aspectLock;
        private readonly KeyboardShortcuts _shortcuts;
        private readonly BottomLeftOverlay _bottomLeft = new();

        private readonly System.Windows.Forms.Timer _volumeDisplayTimer;
        private readonly System.Windows.Forms.Timer _bufferingAnimationTimer;
        private readonly System.Windows.Forms.Timer _waitingCountdownTimer;
        private readonly System.Windows.Forms.Timer _voteTickerTimer;
        private readonly System.Windows.Forms.Timer _nowPlayingTimer;
        private bool _showingWaiting;
        private bool _isBuffering;
        private bool _playlistDialogOpen;

        // The YouTube sign-in window for yt-dlp (prototype): opened with the button, or once by itself when YouTube asks.
        private readonly Func<string?, Form>? _createYouTubeSignIn;
        private Form? _youtubeSignIn;
        private bool _youtubeSignInOffered;
        private string? _pendingYouTubeSignIn;
        private bool _shown;

        /// <param name="videoOutput">The LibVLC player shown in the video area (<c>null</c> shows nothing, e.g. in tests).</param>
        /// <param name="twitchTokens">Set when the bot signs in through the app; enables the sign-in dialog.</param>
        /// <param name="twitchBotName">The expected bot login from the settings (may be empty).</param>
        /// <param name="autoVote">Set when the Twitch bot is on; enables the "Autovote" checkbox.</param>
        /// <param name="voteDisplays">The chat votes whose options the ticker at the bottom shows while they run.</param>
        /// <param name="nowPlaying">When the "now playing" card is due; without one the form makes its own.</param>
        /// <param name="youtubeSignIn">
        /// Creates the YouTube sign-in window (with why it opens by itself, or <c>null</c>); set while yt-dlp uses the app's
        /// sign-in. Adds the "YouTube sign-in" button.
        /// </param>
        public VideoPlayerForm(
            ILog log,
            IPlayback playback,
            IPlaylistManager playlists,
            IAppStartup coordinator,
            MediaPlayer? videoOutput,
            ITwitchConnection? twitch,
            IDeviceCodeSignIn? twitchTokens = null,
            string twitchBotName = "",
            IAutoVoteControl? autoVote = null,
            IReadOnlyList<IVoteDisplay>? voteDisplays = null,
            NowPlayingSchedule? nowPlaying = null,
            AvatarSet? avatars = null,
            Func<string?, Form>? youtubeSignIn = null)
        {
            _log = log;
            _createYouTubeSignIn = youtubeSignIn;
            _avatars = avatars ?? AvatarSet.None;
            _ownsNowPlaying = nowPlaying == null;
            _nowPlaying = nowPlaying ?? new NowPlayingSchedule(playback);
            _voteDisplays = voteDisplays ?? Array.Empty<IVoteDisplay>();
            _playback = playback;
            _playlists = playlists;
            _coordinator = coordinator;
            _videoOutput = videoOutput;
            _twitchTokens = twitchTokens;
            _twitchBotName = twitchBotName;

            InitializeComponent();

            Text = "YouTube Video Player";
            // Only until Load: then the window takes the largest 16:9 size on the monitor with the mouse.
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1280, 760);
            KeyPreview = true;

            // The video view must be added first so it fills the space left by the docked control panel.
            // Black where there is no picture, e.g. while the next video waits for a vote.
            _videoView = new VideoView { Dock = DockStyle.Fill, BackColor = Color.Black };
            Controls.Add(_videoView);

            // Now and then the video that plays: slides in at the bottom left, behind the strip.
            _nowPlayingCard = new NowPlayingCard { NextAvatar = _avatars.NextCurrent };
            Controls.Add(_nowPlayingCard);
            _nowPlayingCard.BringToFront();

            // Status texts ("Loading..."), or during a chat vote a ticker with the options (cross-faded inside one strip).
            _titleStrip = new TitleStrip();
            Controls.Add(_titleStrip);
            _titleStrip.BringToFront();
            _volumeLabel = CreateOverlayPill("volume", OverlayStyle.VolumeGlyph, string.Empty, animated: false);
            // The labels in the middle of the video, in the style of the title strip.
            _bufferingLabel = CreateOverlayPill("buffering", OverlayStyle.BufferingGlyph, "Buffering", animated: true);
            _waitingLabel = CreateOverlayPill("waiting", OverlayStyle.WaitingGlyph, "Waiting for vote to finish...", animated: false);
            _resumeLabel = CreateOverlayPill("resume", OverlayStyle.ConnectionLostGlyph, "Connection lost - resuming", animated: true);
            // The wolf that waits: buffering, waiting for a vote, a lost connection and a reload (the volume keeps its icon).
            _bufferingLabel.Avatar = _avatars.Waiting;
            _waitingLabel.Avatar = _avatars.Waiting;
            _resumeLabel.Avatar = _avatars.Waiting;

            // While the next video waits for a vote, the time left counts down once a second.
            _waitingCountdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _waitingCountdownTimer.Tick += (_, __) => UpdateWaitingText();

            // While a vote is shown, its time left counts down once a second.
            _voteTickerTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _voteTickerTimer.Tick += (_, __) => UpdateVoteTicker();

            // While the card is up, its position and bar follow the video once a second.
            _nowPlayingTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _nowPlayingTimer.Tick += (_, __) => UpdateNowPlayingContent();

            _volumeDisplayTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            _volumeDisplayTimer.Tick += (_, __) =>
            {
                _volumeLabel.Visible = false;
                _volumeDisplayTimer.Stop();
            };

            // The dots of the buffering and the resume label, 500ms per step
            _bufferingAnimationTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _bufferingAnimationTimer.Tick += (_, __) =>
            {
                _bufferingLabel.NextFrame();
                _resumeLabel.NextFrame();
            };

            _controlBar = new ControlBar(
                log, playback, twitch, autoVote, canSignInToTwitch: _twitchTokens != null, offersYouTubeSignIn: _createYouTubeSignIn != null);
            _controlBar.PlaylistsRequested += (_, __) => ShowPlaylistDialog();
            _controlBar.FullscreenRequested += (_, __) => _windowModes!.ToggleFullscreen();
            _controlBar.BorderlessRequested += (_, __) => _windowModes!.ToggleBorderless();
            _controlBar.YouTubeSignInRequested += (_, __) => ShowYouTubeSignIn(reason: null);
            _controlBar.TwitchSignInRequested += (_, __) => ShowTwitchLoginDialog();
            Controls.Add(_controlBar);

            Shown += (_, __) =>
            {
                _shown = true;
                if (_pendingYouTubeSignIn is { } reason)
                {
                    _pendingYouTubeSignIn = null;
                    ShowYouTubeSignIn(reason);
                }
            };

            _windowModes = new WindowModeController(this, _videoView, _controlBar);
            _windowModes.ModeChanged += (_, __) => UpdateTitleLabelPosition();
            // The video area keeps 16:9 whatever the window is dragged to (the control bar is not part of it).
            _aspectLock = new AspectRatioLock(this, _controlBar, _windowModes);
            _videoView.DoubleClick += (_, __) => _windowModes.ToggleFullscreen();

            Resize += (_, __) =>
            {
                UpdateTitleLabelPosition();
                CenterOverlay(_bufferingLabel);
                CenterOverlay(_waitingLabel);
                CenterOverlay(_resumeLabel);
            };
            _videoView.Resize += (_, __) => UpdateTitleLabelPosition();
            _shortcuts = new KeyboardShortcuts()
                .On(_windowModes.ToggleFullscreen, Keys.F11)
                .On(() => _windowModes.LeaveCurrentMode(), Keys.Escape)
                .On(() => ChangeVolume(() => _playback.AdjustVolume(VolumeStep)), Keys.Oemplus, Keys.Add)
                .On(() => ChangeVolume(() => _playback.AdjustVolume(-VolumeStep)), Keys.OemMinus, Keys.Subtract)
                .On(() => ChangeVolume(_playback.ToggleMute), Keys.M);
            KeyDown += OnKeyDown;
            Load += OnLoad;
            FormClosing += OnFormClosing;

            SubscribeToManagers();
        }

        private void SubscribeToManagers()
        {
            _playback.LoadingStarted += OnLoadingStarted;
            _playback.StateChanged += OnPlaybackStateChanged;
            _playback.NowPlayingChanged += OnNowPlayingChanged;
            _playback.BufferingChanged += OnBufferingChanged;
            _coordinator.NoVideosAvailable += OnNoVideosAvailable;

            foreach (var votes in _voteDisplays)
                votes.DisplayChanged += OnVoteDisplayChanged;

            _nowPlaying.Changed += OnNowPlayingScheduleChanged;
            _nowPlayingCard.VisibleChanged += OnNowPlayingCardVisibleChanged;
            _titleStrip.VisibleChanged += OnTitleStripVisibleChanged;
        }

        private void UnsubscribeFromManagers()
        {
            _playback.LoadingStarted -= OnLoadingStarted;
            _playback.StateChanged -= OnPlaybackStateChanged;
            _playback.NowPlayingChanged -= OnNowPlayingChanged;
            _playback.BufferingChanged -= OnBufferingChanged;
            _coordinator.NoVideosAvailable -= OnNoVideosAvailable;
            _controlBar.Detach();

            foreach (var votes in _voteDisplays)
                votes.DisplayChanged -= OnVoteDisplayChanged;

            _nowPlaying.Changed -= OnNowPlayingScheduleChanged;
            _nowPlayingCard.VisibleChanged -= OnNowPlayingCardVisibleChanged;
            _titleStrip.VisibleChanged -= OnTitleStripVisibleChanged;
        }

        #region Layout helpers

        private void UpdateTitleLabelPosition()
        {
            // 10 px from the left and the bottom of the video; the strip sizes itself to its text (the ticker to all of it).
            // The card sits in the same place, behind the strip; they are never up at the same time.
            var videoBounds = _videoView.Bounds;
            var availableWidth = Math.Max(100, _videoView.ClientSize.Width - 20);
            var bottomLeft = new Point(videoBounds.Left + 10, Math.Max(40, videoBounds.Bottom - 10));
            _nowPlayingCard.AvailableWidth = availableWidth;
            _nowPlayingCard.BottomLeft = bottomLeft;
            _nowPlayingCard.BringToFront();
            _titleStrip.AvailableWidth = availableWidth;
            _titleStrip.BottomLeft = bottomLeft;
            _titleStrip.BringToFront();
        }

        private OverlayPill CreateOverlayPill(string name, char icon, string text, bool animated)
        {
            var pill = new OverlayPill(icon) { Name = name, Text = text, Animated = animated };
            Controls.Add(pill);
            pill.BringToFront();
            return pill;
        }

        private void CenterOverlay(Control label)
        {
            var x = (ClientSize.Width - label.Width) / 2;
            var y = (ClientSize.Height - label.Height) / 2;
            label.Location = new Point(Math.Max(0, x), Math.Max(0, y));
            label.BringToFront();
        }

        /// <summary>
        /// Shows a status text in the strip (empty hides it). During a vote it is kept behind the ticker and comes back
        /// afterwards. The video's own title is on the "now playing" card instead.
        /// </summary>
        private void ShowTitle((string Text, AnimatedAvatar? Avatar) status) => ShowTitle(status.Text, status.Avatar);

        private void ShowTitle(string text, AnimatedAvatar? avatar = null)
        {
            _bottomLeft.SetStatus(text, avatar);
            UpdateTitleLabelPosition();
            UpdateNowPlayingCard();
            ApplyStrip();
        }

        /// <summary>
        /// The bottom left shows one thing at a time (<see cref="BottomLeftOverlay"/>): the strip gets its content once the
        /// card is completely gone. Called again when the card has disappeared.
        /// </summary>
        private void ApplyStrip()
        {
            if (IsDisposed || Disposing || !_bottomLeft.CanApplyStrip(_nowPlayingCard.Visible))
                return;

            _titleStrip.Title = _bottomLeft.StatusText;
            _titleStrip.TitleAvatar = _bottomLeft.StatusAvatar;
            _titleStrip.Ticker = _bottomLeft.Ticker;
            if (_bottomLeft.Ticker is { } ticker)
                _titleStrip.TickerAvatar = _avatars.ForVote(ticker.Ending); // kept while the ticker fades out
        }

        private void OnNowPlayingCardVisibleChanged(object? sender, EventArgs e)
        {
            if (!_nowPlayingCard.Visible)
                ApplyStrip();
        }

        private void OnTitleStripVisibleChanged(object? sender, EventArgs e)
        {
            if (!_titleStrip.Visible)
                UpdateNowPlayingCard();
        }

        private void OnNowPlayingScheduleChanged(object? sender, EventArgs e) => UpdateNowPlayingCard();

        /// <summary>
        /// Brings the card up or takes it down, as <see cref="BottomLeftOverlay.ShouldShowCard"/> decides. No vote brings the
        /// card up: the schedule is <see cref="NowPlayingSchedule.Blocked"/> meanwhile.
        /// </summary>
        private void UpdateNowPlayingCard()
        {
            if (IsDisposed || Disposing)
                return;

            var show = _bottomLeft.ShouldShowCard(
                _nowPlaying.IsShown, _nowPlaying.CanShow, _nowPlayingCard.Showing, _titleStrip.Visible);
            if (show)
            {
                UpdateNowPlayingContent();
                _nowPlayingTimer.Start();
            }
            else
            {
                _nowPlayingTimer.Stop();
            }

            if (_nowPlayingCard.Showing == show)
                return;

            _nowPlayingCard.Showing = show;
            NowPlayingCardShowingChanged?.Invoke(this, show);
        }

        /// <inheritdoc/>
        public event EventHandler<bool>? NowPlayingCardShowingChanged;

        /// <summary>The playing video, its position and length; kept while the card slides out.</summary>
        private void UpdateNowPlayingContent()
        {
            if (_playback.Current is { } current)
                _nowPlayingCard.Content = new NowPlayingCardContent(current.Title, _playback.Position, _playback.Length);
        }

        private void OnVoteDisplayChanged(object? sender, EventArgs e) => UpdateVoteTicker();

        /// <summary>
        /// While a chat vote runs, the strip at the bottom scrolls its options, counts and time left instead of the title.
        /// Only one vote runs at a time.
        /// </summary>
        private void UpdateVoteTicker()
        {
            _bottomLeft.SetVotes(_voteDisplays.Select(v => v.Display));
            _nowPlaying.Blocked = _bottomLeft.VoteRunning;

            UpdateNowPlayingCard();
            ApplyStrip();

            if (!_bottomLeft.VoteRunning)
                _voteTickerTimer.Stop();
            else if (!_voteTickerTimer.Enabled)
                _voteTickerTimer.Start();
        }

        #endregion

        #region Manager events

        private void OnLoadingStarted(object? sender, EventArgs e) => ShowTitle("Loading next video...", _avatars.Waiting);

        private void OnPlaybackStateChanged(object? sender, EventArgs e)
        {
            UpdateWaitingDisplay();
            UpdateOverlayLabels();
            if (_playback.IsStandby)
                ShowTitle(_playback.IsStandbyReady
                    ? ("Ready - press Play to start", _avatars.Ok)
                    : ("Loading first video...", _avatars.Waiting));
            UpdateNowPlayingCard();
        }

        /// <summary>
        /// While the next video waits for a vote, the picture is black and a label in the middle counts down the time
        /// left. The title of the finished video is hidden; the next video shows its own.
        /// </summary>
        private void UpdateWaitingDisplay()
        {
            if (_playback.IsWaitingForHold == _showingWaiting)
                return;

            _showingWaiting = _playback.IsWaitingForHold;
            if (_showingWaiting)
            {
                ShowTitle(string.Empty);
                UpdateWaitingText();
                _waitingLabel.Visible = true;
                CenterOverlay(_waitingLabel);
                _waitingCountdownTimer.Start();
            }
            else
            {
                _waitingCountdownTimer.Stop();
                _waitingLabel.Visible = false;
            }
        }

        private void UpdateWaitingText()
        {
            // Rounded up, so the label shows 0:00 only when the vote is really over.
            _waitingLabel.Text = _playback.HoldRemaining is { } remaining
                ? $"Waiting for vote to finish... {FormatCountdown(remaining)}"
                : "Waiting for vote to finish...";
            if (_waitingLabel.Visible)
                CenterOverlay(_waitingLabel); // its width follows the text
        }

        private static string FormatCountdown(TimeSpan remaining)
        {
            var seconds = (int)Math.Ceiling(remaining.TotalSeconds);
            return $"{seconds / 60}:{seconds % 60:00}";
        }

        /// <summary>A new video: its title goes on the card (the schedule brings it up), the strip's status text goes.</summary>
        private void OnNowPlayingChanged(object? sender, NowPlaying nowPlaying)
        {
            UpdateNowPlayingContent();
            ShowTitle(string.Empty);
        }

        private void OnBufferingChanged(object? sender, bool isBuffering)
        {
            _isBuffering = isBuffering;
            UpdateOverlayLabels();
        }

        /// <summary>
        /// The labels in the middle of the video: while the stream of the video broke off and it is resumed, one says
        /// so, instead of the buffering label, which would sit in the same place (the resumed stream buffers too).
        /// </summary>
        private void UpdateOverlayLabels()
        {
            var resuming = _playback.IsResuming;
            var buffering = _isBuffering && !resuming;

            if (resuming)
                UpdateResumeText(); // also a reload that turns into a resume, or the other way round

            if (resuming && !_resumeLabel.Visible)
            {
                _resumeLabel.ResetFrame();
                _resumeLabel.Visible = true;
                CenterOverlay(_resumeLabel);
            }
            else if (!resuming)
            {
                _resumeLabel.Visible = false;
            }

            if (buffering && !_bufferingLabel.Visible)
            {
                _bufferingLabel.ResetFrame();
                _bufferingLabel.Visible = true;
                CenterOverlay(_bufferingLabel);
            }
            else if (!buffering)
            {
                _bufferingLabel.Visible = false;
            }

            if (resuming || buffering)
                _bufferingAnimationTimer.Start();
            else
                _bufferingAnimationTimer.Stop();
        }

        private void UpdateResumeText()
        {
            var at = _playback.ResumePosition is { } position ? " at " + PositionText.Format(position) : string.Empty;
            _resumeLabel.Icon = _playback.IsReloading ? OverlayStyle.ReloadGlyph : OverlayStyle.ConnectionLostGlyph;
            _resumeLabel.Text = _playback.IsReloading ? $"Reloading - continuing{at}" : $"Connection lost - resuming{at}";
            if (_resumeLabel.Visible)
                CenterOverlay(_resumeLabel); // its width follows the text
        }


        private void ShowVolumeDisplay()
        {
            _volumeLabel.Icon = _playback.IsMuted ? OverlayStyle.MuteGlyph : OverlayStyle.VolumeGlyph;
            _volumeLabel.Text = _playback.IsMuted ? "Muted" : $"Volume {_playback.Volume}%";
            _volumeLabel.Location = new Point(ClientSize.Width - _volumeLabel.Width - 10, 10);
            _volumeLabel.Visible = true;
            _volumeLabel.BringToFront();
            _volumeDisplayTimer.Stop();
            _volumeDisplayTimer.Start();
        }

        private void OnNoVideosAvailable(object? sender, EventArgs e)
        {
            ShowTitle(string.Empty);
            if (_playlistDialogOpen)
                return;

            var message = _playlists.Playlists.Count == 0
                ? "There are no playlists yet. Add a YouTube playlist to start playing."
                : "None of the playlists could be loaded. Check your internet connection or update the playlists.";
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            ShowPlaylistDialog();
        }

        /// <summary>
        /// YouTube asked yt-dlp for a sign-in: opens the sign-in window by itself, once per run (later requests are only
        /// logged by yt-dlp; the button opens it any time). Before the window is shown, it opens once it is.
        /// </summary>
        public void OfferYouTubeSignIn(string reason)
        {
            if (_createYouTubeSignIn == null || _youtubeSignInOffered || IsDisposed)
                return;

            _youtubeSignInOffered = true;
            _log.Log($"Opening the YouTube sign-in window: {reason}");
            if (_shown)
                ShowYouTubeSignIn(reason);
            else
                _pendingYouTubeSignIn = reason;
        }

        /// <summary>
        /// Opens the sign-in window, or brings it to the front if it is open. Not modal and the window mode stays: the
        /// player goes on (a borderless capture source stays as it is), and an owned window stays above the player.
        /// </summary>
        private void ShowYouTubeSignIn(string? reason)
        {
            if (_createYouTubeSignIn == null || IsDisposed)
                return;

            if (_youtubeSignIn is { IsDisposed: false } open)
            {
                open.Activate();
                return;
            }

            var window = _createYouTubeSignIn(reason);
            window.FormClosed += (_, __) =>
            {
                if (ReferenceEquals(_youtubeSignIn, window))
                    _youtubeSignIn = null;
            };
            _youtubeSignIn = window;
            window.Show(this);
        }

        private void ShowTwitchLoginDialog()
        {
            if (_twitchTokens == null)
                return;

            _windowModes.LeaveCurrentMode();
            using var dialog = new TwitchLoginDialog(_log, _twitchTokens, _twitchBotName);
            dialog.ShowDialog(this);
        }

        #endregion

        #region Playlists

        private void ShowPlaylistDialog()
        {
            if (_playlistDialogOpen)
                return;

            // Leave fullscreen/borderless so the dialog is not hidden behind a topmost window.
            _windowModes.LeaveCurrentMode();

            _playlistDialogOpen = true;
            try
            {
                using var dialog = new PlaylistDialog(_log, _playlists);
                dialog.ShowDialog(this);
            }
            finally
            {
                _playlistDialogOpen = false;
            }
        }

        #endregion

        #region Form events and keyboard input

        /// <summary>Keeps the video area at 16:9 (exposed for tests).</summary>
        internal AspectRatioLock AspectLock => _aspectLock;

        private void OnLoad(object? sender, EventArgs e)
        {
            // A form placed by its caller (tests show it off-screen) stays where it is.
            if (StartPosition != FormStartPosition.Manual)
            {
                var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
                _aspectLock.FitToWorkArea(workArea);
                // The invisible resize border is only measurable once the window is on screen: fit once more, so the
                // visible frame fills the work area.
                var startBounds = Bounds;
                Shown += (_, __) =>
                {
                    if (Bounds == startBounds && WindowState == FormWindowState.Normal && !_windowModes.IsFullscreen)
                        _aspectLock.FitToWorkArea(workArea);
                };
            }

            _videoView.MediaPlayer = _videoOutput;
            ShowTitle("Loading playlists...");
            _coordinator.StartAsync().FireAndForget(_log, "Starting the player failed.");
        }

        private void OnKeyDown(object? sender, KeyEventArgs e) => _shortcuts.Handle(e.KeyCode);

        /// <summary>Changes the volume from the keyboard and shows the new value at the top right for a moment.</summary>
        private void ChangeVolume(Action change)
        {
            change();
            ShowVolumeDisplay();
        }

        private void OnFormClosing(object? sender, FormClosingEventArgs e)
        {
            UnsubscribeFromManagers();
            _volumeDisplayTimer.Dispose();
            _bufferingAnimationTimer.Dispose();
            _waitingCountdownTimer.Dispose();
            _voteTickerTimer.Dispose();
            _nowPlayingTimer.Dispose();
            if (_ownsNowPlaying)
                _nowPlaying.Dispose();
            _videoView.MediaPlayer = null;
        }

        #endregion
    }
}

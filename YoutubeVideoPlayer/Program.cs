using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LibVLCSharp.Shared;
using YouTubeVideoPlayer.AudioCues;
using YouTubeVideoPlayer.Infrastructure;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.UI;
using YouTubeVideoPlayer.YouTube;
using YouTubeVideoPlayer.YouTube.YtDlp;

namespace YouTubeVideoPlayer
{
    /// <summary>
    /// Composition root: creates the managers, wires them together and disposes them on exit. The Twitch bot's parts are
    /// put together by <see cref="TwitchFeatures"/>, its chat commands by <see cref="Twitch.Commands.ChatCommandCatalog"/>.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // Initialize LibVLC native libraries
            Core.Initialize();

            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();

            // The managers capture the UI context when they are created, so install it before creating them.
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

            // The one log of the app (errorlog.txt next to the exe); every part that logs gets it.
            var log = new FileLog();
            if (YouTubeSignInMode.IsRequested(args))
            {
                // Leaves the log of a player that may be running as it is.
                YouTubeSignInMode.Run(log);
                return;
            }

            log.Clear();

            // YoutubeExplode or yt-dlp, with the other as fallback, as appsettings.json says.
            var appSettings = AppSettings.Load(log);
            using var youtubeBackends = YouTubeBackends.Create(log, appSettings.YouTube);
            log.Log($"YouTube backend: {youtubeBackends.Description}.");
            if (youtubeBackends.Problem != null)
            {
                log.Log(youtubeBackends.Problem);
                MessageBox.Show(youtubeBackends.Problem, "yt-dlp not found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            // Only tells the user when a newer yt-dlp has been released; the app never updates it.
            using var updateHttp = new HttpClient();
            var ytDlpUpdateNotice = youtubeBackends.YtDlpRunner is { } ytDlpRunner && appSettings.YouTube.YtDlp.CheckForUpdates
                ? Task.Run(() => YtDlpUpdateCheck.CheckAsync(log, ytDlpRunner, updateHttp, TimeProvider.System, CancellationToken.None))
                : null;

            var youtube = youtubeBackends.Service;
            var playlists = new PlaylistManager(log, youtube, new PlaylistStore(log), new PlaylistCache(log));

            VlcMediaPlayer player;
            try
            {
                player = new VlcMediaPlayer(log);
            }
            catch (Exception ex)
            {
                log.Log("Initializing the media player failed.", ex);
                MessageBox.Show($"Initialisierungsfehler: {ex.Message}");
                return;
            }

            var playback = new PlaybackManager(log, youtube, playlists, player);
            // When the "now playing" card is up: at every video start, every 10 minutes, and on !current.
            using var nowPlaying = new NowPlayingSchedule(playback);
            using var avatars = AvatarSet.Load(log);
            var twitch = TwitchFeatures.Create(log, TwitchSettings.Load(log), playback, playlists, youtube, nowPlaying.Show);

            using var coordinator = new AppCoordinator(log, playback, playlists, playlists, twitch?.Chat);
            using var swapScheduler = new PlaylistSwapScheduler(
                log,
                playlists,
                playback,
                twitch == null ? null : () => twitch.VoteRegistry.IsAnyRunning,
                autoVoteLeadTime: twitch?.AutoVote.LeadTime);

            try
            {
                var form = new VideoPlayerForm(
                    log,
                    playback,
                    playlists,
                    coordinator,
                    player.MediaPlayer,
                    twitch?.Chat,
                    twitch?.Tokens,
                    twitch?.BotLogin ?? string.Empty,
                    twitch?.AutoVote,
                    twitch?.VoteRegistry.Displays,
                    nowPlaying,
                    avatars,
                    youtubeBackends is { OffersSignIn: true, YtDlpRunner: { } signInYtDlp }
                        ? reason => new YouTubeSignInDialog(log, YouTubeSignInMode.TestLookup(log, signInYtDlp.ExecutablePath), reason: reason)
                        : null);

                // Sound clips at moments of videos, votes and overlays, as audiocues.json says (the editor is its own exe).
                // Disposed at the end of this block, before the player whose LibVLC instance the clips share.
                using var audioCues = AudioCueFeatures.Create(
                    log, new AudioCuePaths(), new VlcClipPlayer(log, player.LibVLC), playback, playback, playlists, twitch, form);

                // YouTube asked yt-dlp for a sign-in (the bot check): the sign-in window opens by itself, once.
                var ui = SynchronizationContext.Current!;
                youtubeBackends.SignInRequested += (_, reason) => ui.Post(_ => form.OfferYouTubeSignIn(reason), null);

                if (ytDlpUpdateNotice != null)
                {
                    // Once the window is up (the check never fails: problems are only logged). OK just closes the box.
                    form.Shown += async (_, _) =>
                    {
                        var notice = await ytDlpUpdateNotice;
                        if (notice != null && !form.IsDisposed)
                            MessageBox.Show(form, notice, "yt-dlp update available", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    };
                }

                Application.Run(form);
            }
            finally
            {
                twitch?.Dispose();
                playback.Dispose();
                player.Dispose();
            }
        }
    }
}

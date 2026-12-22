using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using YouTubeVideoPlayer.AudioCues;
using YouTubeVideoPlayer.AudioCues.Sources;
using YouTubeVideoPlayer.Playback;
using YouTubeVideoPlayer.Playlists;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.Twitch.Voting;
using YouTubeVideoPlayer.UI;
using YouTubeVideoPlayer.YouTube;

namespace YouTubeVideoPlayer.Tests.AudioCues;

/// <summary>What the app's own events become for the cues.</summary>
public class CueSourceTests
{
    private readonly FakeTimeProvider _time = new();

    private static List<CueOccurrence> Record(ICueEventSource source)
    {
        var occurred = new List<CueOccurrence>();
        source.Occurred += (_, o) => occurred.Add(o);
        return occurred;
    }

    private static (CueEvent, CuePhase)[] Kinds(IEnumerable<CueOccurrence> occurred) =>
        occurred.Select(o => (o.Event, o.Phase)).ToArray();

    [Fact]
    public void AVideo_StartsAndEnds_WithYouTubesLength()
    {
        var playback = Substitute.For<IVideoCourse>();
        using var source = new VideoCueSource(playback, _time);
        var occurred = Record(source);
        var video = new NowPlaying("id", "Title", TimeSpan.FromMinutes(3));

        playback.NowPlayingChanged += Raise.Event<EventHandler<NowPlaying>>(playback, video);
        playback.VideoFinished += Raise.Event<EventHandler<NowPlaying>>(playback, video);

        Assert.Equal(new[] { (CueEvent.Video, CuePhase.Start), (CueEvent.Video, CuePhase.End) }, Kinds(occurred));
        Assert.Equal(TimeSpan.FromMinutes(3), occurred[0].Length);
        Assert.Same(occurred[0].Instance, occurred[1].Instance);
        Assert.All(occurred, o => Assert.True(o.OnTimeline));
    }

    [Fact]
    public void TheLabelsInTheMiddle_BeginAndEndOnce()
    {
        var playback = Substitute.For<IPlaybackStatus>();
        using var source = new PlaybackStatusCueSource(playback, _time);
        var occurred = Record(source);
        void Change() => playback.StateChanged += Raise.Event();

        Change(); // something else changed
        Assert.Empty(occurred);

        playback.IsWaitingForHold.Returns(true);
        Change();
        Change();
        playback.IsWaitingForHold.Returns(false);
        playback.IsResuming.Returns(true);
        Change();
        playback.IsResuming.Returns(false);
        Change();

        Assert.Equal(new[]
        {
            (CueEvent.WaitingForVote, CuePhase.Start), (CueEvent.WaitingForVote, CuePhase.End),
            (CueEvent.ConnectionLost, CuePhase.Start), (CueEvent.ConnectionLost, CuePhase.End)
        }, Kinds(occurred));
        Assert.Same(occurred[0].Instance, occurred[1].Instance);
    }

    [Fact]
    public void TheCard_AppearsAndGoes()
    {
        var card = Substitute.For<INowPlayingCardEvents>();
        using var source = new NowPlayingCardCueSource(card, _time);
        var occurred = Record(source);

        foreach (var showing in new[] { false, true, true, false, true })
            card.NowPlayingCardShowingChanged += Raise.Event<EventHandler<bool>>(card, showing);

        Assert.Equal(new[] { CuePhase.Start, CuePhase.End, CuePhase.Start }, occurred.Select(o => o.Phase));
        Assert.NotSame(occurred[0].Instance, occurred[2].Instance);
    }

    [Fact]
    public void ANewPlaylist_BeginsWithItsFirstVideo()
    {
        var playlists = Substitute.For<IPlaylistPool>();
        var playback = Substitute.For<INowPlayingInfo>();
        playlists.IsInPool("new").Returns(true);
        using var source = new PlaylistChangedCueSource(new PlaylistBeginDetector(playlists, playback), _time);
        var occurred = Record(source);
        void Play(string id) => playback.NowPlayingChanged +=
            Raise.Event<EventHandler<NowPlaying>>(playback, new NowPlaying(id, id, null));

        Play("new"); // nothing was selected
        playlists.PoolChanged += Raise.Event<EventHandler<PoolChangedEventArgs>>(playlists, new PoolChangedEventArgs(false));
        Play("new"); // only an update
        Assert.Empty(occurred);

        playlists.PoolChanged += Raise.Event<EventHandler<PoolChangedEventArgs>>(playlists, new PoolChangedEventArgs(true, true));
        Play("old"); // a vote winner from the old playlist
        Assert.Empty(occurred);
        Play("new");
        Play("new");
        Assert.Equal(new[] { (CueEvent.PlaylistChanged, CuePhase.Start) }, Kinds(occurred));
    }

    [Fact]
    public void TheMainChannel_GoesLive()
    {
        var alerts = Substitute.For<ILiveAlerts>();
        using var source = new MainChannelLiveCueSource(alerts, _time);
        var occurred = Record(source);

        alerts.WentLive += Raise.Event();

        Assert.Equal(new[] { (CueEvent.MainChannelLive, CuePhase.Start) }, Kinds(occurred));
    }

    /// <summary>The real vote managers on a fake clock.</summary>
    private sealed class Votes : IDisposable
    {
        public Votes()
        {
            var chat = Chat.Channel(out _);
            var playback = Substitute.For<IPlaybackControl>();
            playback.Current.Returns(new NowPlaying("current", "Current", null));
            var videos = Substitute.For<IVideoSource>();
            videos.GetNextVideoIds(Arg.Any<int>(), Arg.Any<string?>())
                .Returns(call => new[] { "a", "b", "c", "d", "e", "f" }.Take(call.ArgAt<int>(0)).ToList());
            var youTube = Substitute.For<IYouTubeService>();
            youTube.GetVideoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult(new YouTubeVideoDetails(call.ArgAt<string>(0), null)));

            Next = new SkipVoteManager(
                TestLog.Null, chat, playback, videos, youTube, TimeSpan.FromMinutes(2), SkipVoteManager.OptionCount, Time, new Random(1));
            Skip = new VoteSkipManager(TestLog.Null, chat, playback, Next, () => 2, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30),
                new ViewerCooldown(TimeSpan.FromMinutes(60), Time), new VoteSkipQuorum(100), Time);
            _sources = new[] { new VoteCueSource(Next, Time), new VoteCueSource(Skip, Time) };
            foreach (var source in _sources)
                source.Occurred += (_, o) => Occurred.Add(o);
        }

        private readonly VoteCueSource[] _sources;

        public FakeTimeProvider Time { get; } = new();

        public SkipVoteManager Next { get; }

        public VoteSkipManager Skip { get; }

        public List<CueOccurrence> Occurred { get; } = new();

        public static ChatUser User(string name) => ChatUser.From(Chat.Command("!x", user: name));

        /// <summary>Moves the clock on in seconds, so delays that start after another one run too.</summary>
        public async Task AdvanceAsync(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                Time.Advance(TimeSpan.FromSeconds(1));
                for (var round = 0; round < 10; round++)
                    await Task.Yield();
            }

            await Async.SettleAsync();
        }

        public void Dispose()
        {
            foreach (var source in _sources)
                source.Dispose();
            Skip.Dispose();
            Next.Dispose();
        }
    }

    [Fact]
    public void AVoteForTheNextVideo_StartsWithItsCountdown_AndEndsWithTheResult() => UiContext.Run(async () =>
    {
        using var votes = new Votes();
        await votes.Next.StartAsync("mod");
        await Async.WaitUntilAsync(() => votes.Next.IsRunning);
        await votes.AdvanceAsync(1);
        Assert.Empty(votes.Occurred); // the options are still being posted

        await votes.AdvanceAsync(10);
        var start = Assert.Single(votes.Occurred);
        Assert.Equal((CueEvent.NextVideoVote, CuePhase.Start), (start.Event, start.Phase));
        Assert.Equal(TimeSpan.FromMinutes(2), start.Length);
        Assert.Equal(start.Time + start.Length, start.EndsAt);

        await votes.AdvanceAsync(125);
        Assert.Equal(new[] { (CueEvent.NextVideoVote, CuePhase.Start), (CueEvent.NextVideoVote, CuePhase.End) }, Kinds(votes.Occurred));
        Assert.Same(start.Instance, votes.Occurred[1].Instance);
    });

    [Fact]
    public void TheAutovote_IsItsOwnEvent_AndACancelledOneHasNoEnd() => UiContext.Run(async () =>
    {
        using var votes = new Votes();
        await votes.Next.StartAfterCurrentAsync(TimeSpan.FromMinutes(1));
        await votes.AdvanceAsync(10);

        votes.Next.Cancel(Votes.User("mod"));
        await votes.AdvanceAsync(70);

        Assert.Equal(new[] { (CueEvent.AutoVote, CuePhase.Start), (CueEvent.AutoVote, CuePhase.Cancelled) }, Kinds(votes.Occurred));
    });

    [Theory]
    [InlineData(true, CueOutcome.Passed)]
    [InlineData(false, CueOutcome.Failed)]
    public void ASkipVote_EndsWithItsResult(bool enough, CueOutcome outcome) => UiContext.Run(async () =>
    {
        using var votes = new Votes();
        votes.Skip.Start(Votes.User("one"));
        if (enough)
            votes.Skip.Vote(Votes.User("two"), skip: true);
        await votes.AdvanceAsync(61);

        var end = votes.Occurred[1];
        Assert.Equal((CueEvent.SkipVote, CuePhase.End, outcome), (end.Event, end.Phase, end.Outcome));
    });
}

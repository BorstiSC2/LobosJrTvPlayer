using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using YouTubeVideoPlayer.AudioCues;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.Tests.AudioCues;

/// <summary>When cues play: the triggers, the scheduler and the watch of the video's position.</summary>
public class CueSchedulingTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    private sealed class FakeSource : ICueEventSource
    {
        public event EventHandler<CueOccurrence>? Occurred;

        public void Raise(CueOccurrence occurrence) => Occurred?.Invoke(this, occurrence);

        public void Dispose()
        {
        }
    }

    private sealed class FakeConfig : ICueConfig
    {
        public AudioCueDefaults Defaults { get; } = new();

        public IReadOnlyList<ActiveCue> Cues { get; private set; } = Array.Empty<ActiveCue>();

        public event EventHandler? Changed;

        public void Use(params AudioCueEntry[] entries)
        {
            Cues = entries.Select((e, i) =>
            {
                Assert.True(CueOffset.TryParse(e.Offset, out var offset));
                return new ActiveCue(e, e.Name, i, offset, e.Name + ".mp3");
            }).ToList();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class FakeQueue : IClipQueue
    {
        public List<string> Played { get; } = new();

        public void Enqueue(IReadOnlyList<ActiveCue> cues) => Played.AddRange(cues.Select(c => c.Name));

        public void Dispose()
        {
        }
    }

    /// <summary>A scheduler with a player that is a substitute; its position is set by the test.</summary>
    private sealed class Setup : IDisposable
    {
        private readonly VideoPositionWatch _watch;
        private readonly AudioCueScheduler _scheduler;

        public Setup(params AudioCueEntry[] entries)
        {
            Playback.Current.Returns(_ => Video);
            Playback.Position.Returns(_ => Position);
            Config.Use(entries);
            _watch = new VideoPositionWatch(Playback, Time);
            _scheduler = new AudioCueScheduler(TestLog.Null, new[] { Source }, Config, Queue, _watch, Time);
        }

        public FakeTimeProvider Time { get; } = new();

        public FakeSource Source { get; } = new();

        public FakeConfig Config { get; } = new();

        public FakeQueue Queue { get; } = new();

        public INowPlayingInfo Playback { get; } = Substitute.For<INowPlayingInfo>();

        public NowPlaying? Video { get; private set; }

        public TimeSpan Position { get; set; }

        public bool IsWatching => _watch.IsRunning;

        public NowPlaying StartVideo(TimeSpan? length)
        {
            Video = new NowPlaying("id", "Title", length);
            Position = TimeSpan.Zero;
            Source.Raise(new CueOccurrence(CueEvent.Video, CuePhase.Start, Video, Time.GetUtcNow(), length, OnTimeline: true));
            return Video;
        }

        public void EndVideo() =>
            Source.Raise(new CueOccurrence(CueEvent.Video, CuePhase.End, Video!, Time.GetUtcNow(), OnTimeline: true));

        public object StartVote(TimeSpan duration, CueEvent cueEvent = CueEvent.SkipVote)
        {
            var vote = new object();
            var now = Time.GetUtcNow();
            Source.Raise(new CueOccurrence(cueEvent, CuePhase.Start, vote, now, duration, now + duration));
            return vote;
        }

        public void EndVote(object vote, CueOutcome outcome, CuePhase phase = CuePhase.End) =>
            Source.Raise(new CueOccurrence(CueEvent.SkipVote, phase, vote, Time.GetUtcNow(), Outcome: outcome));

        /// <summary>The video plays on to a position, in steps like the real one.</summary>
        public async Task PlayToAsync(TimeSpan position)
        {
            // Only the last stretch matters; VideoPositionWatch takes a longer step for a seek.
            var from = position - TimeSpan.FromSeconds(2);
            if (from > Position)
            {
                Position = from;
                await TickAsync();
            }

            while (Position < position)
            {
                Position += TimeSpan.FromSeconds(1);
                await TickAsync();
            }
        }

        public async Task TickAsync(TimeSpan? by = null)
        {
            Time.Advance(by ?? VideoPositionWatch.Interval);
            await Async.SettleAsync();
        }

        public void Dispose()
        {
            _scheduler.Dispose();
            _watch.Dispose();
        }
    }

    private static AudioCueEntry Cue(
        string name, CueEvent cueEvent, CueAnchor anchor, string offset = "0:00", double? percent = null, int order = 0,
        CueOutcome outcome = CueOutcome.Any) =>
        new() { Name = name, Event = cueEvent, Anchor = anchor, Offset = offset, Percent = percent, Order = order, Outcome = outcome };

    private static void Run(Func<Setup, Task> test, params AudioCueEntry[] entries) => UiContext.Run(async () =>
    {
        using var setup = new Setup(entries);
        await test(setup);
    });

    [Fact]
    public void AtTheStart_CuesPlayByOrder_ThenByTheirPlaceInTheFile() => Run(setup =>
    {
        setup.StartVideo(TenMinutes);

        Assert.Equal(new[] { "first", "second", "third" }, setup.Queue.Played);
        Assert.False(setup.IsWatching); // nothing waits for a position
        return Task.CompletedTask;
    },
        Cue("third", CueEvent.Video, CueAnchor.Start, order: 5),
        Cue("first", CueEvent.Video, CueAnchor.Start, order: 1),
        Cue("second", CueEvent.Video, CueAnchor.Start, order: 1),
        Cue("other", CueEvent.NowPlayingCard, CueAnchor.Start));

    [Fact]
    public void BeforeTheEnd_IsMeasuredInTheVideo_SoAPauseHoldsIt() => Run(async setup =>
    {
        setup.StartVideo(TenMinutes);
        await setup.PlayToAsync(TimeSpan.FromSeconds(299));

        await setup.TickAsync(TimeSpan.FromMinutes(20)); // paused: the position stays
        Assert.Empty(setup.Queue.Played);

        await setup.PlayToAsync(TimeSpan.FromSeconds(301));
        Assert.Equal(new[] { "five" }, setup.Queue.Played);
        Assert.False(setup.IsWatching);
    }, Cue("five", CueEvent.Video, CueAnchor.End, "-5:00"));

    [Fact]
    public void Halfway_AndAfterTheStart() => Run(async setup =>
    {
        setup.StartVideo(TenMinutes);
        await setup.PlayToAsync(TimeSpan.FromSeconds(31));
        Assert.Equal(new[] { "soon" }, setup.Queue.Played);

        await setup.PlayToAsync(TimeSpan.FromSeconds(301));
        Assert.Equal(new[] { "soon", "half" }, setup.Queue.Played);
    },
        Cue("half", CueEvent.Video, CueAnchor.Percent, percent: 50),
        Cue("soon", CueEvent.Video, CueAnchor.Start, "0:30"));

    [Fact]
    public void ASkippedVideo_NeverReachesItsEnd() => Run(async setup =>
    {
        setup.StartVideo(TenMinutes);
        setup.StartVideo(TimeSpan.FromHours(1)); // skipped to another one
        await setup.PlayToAsync(TimeSpan.FromSeconds(301));

        Assert.Empty(setup.Queue.Played);
    },
        Cue("five", CueEvent.Video, CueAnchor.End, "-5:00"),
        Cue("end", CueEvent.Video, CueAnchor.End));

    [Fact]
    public void AtTheEnd_AndAfterIt_EvenOverTheNextVideo() => Run(async setup =>
    {
        setup.StartVideo(TenMinutes);
        setup.EndVideo();
        Assert.Equal(new[] { "end", "all" }, setup.Queue.Played);

        setup.StartVideo(null);
        await setup.TickAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { "end", "all", "after" }, setup.Queue.Played);
    },
        Cue("after", CueEvent.Video, CueAnchor.End, "0:10"),
        Cue("end", CueEvent.Video, CueAnchor.End),
        Cue("all", CueEvent.Video, CueAnchor.Percent, percent: 100));

    [Fact]
    public void WithoutALength_OrWithTooShortAVideo_ThereIsNoTimeBeforeTheEnd() => Run(async setup =>
    {
        setup.StartVideo(null);
        await setup.PlayToAsync(TimeSpan.FromMinutes(6));
        setup.StartVideo(TimeSpan.FromMinutes(3));
        await setup.PlayToAsync(TimeSpan.FromMinutes(2));

        Assert.Empty(setup.Queue.Played);
    },
        Cue("five", CueEvent.Video, CueAnchor.End, "-5:00"));

    [Fact]
    public void AResumedStream_NeitherRepeatsNorSkipsAhead() => Run(async setup =>
    {
        setup.StartVideo(TenMinutes);
        await setup.PlayToAsync(TimeSpan.FromSeconds(31));
        Assert.Equal(new[] { "soon" }, setup.Queue.Played);

        // VLC reports 0 while it seeks to a few seconds before the break.
        setup.Position = TimeSpan.Zero;
        await setup.TickAsync();
        setup.Position = TimeSpan.FromSeconds(28);
        await setup.TickAsync();
        await setup.PlayToAsync(TimeSpan.FromSeconds(35));

        Assert.Equal(new[] { "soon" }, setup.Queue.Played);
    },
        Cue("soon", CueEvent.Video, CueAnchor.Start, "0:30"),
        Cue("half", CueEvent.Video, CueAnchor.Percent, percent: 50));

    [Fact]
    public void AVote_IsMeasuredOnTheClock() => Run(async setup =>
    {
        var vote = setup.StartVote(TimeSpan.FromMinutes(2));
        Assert.Equal(new[] { "start" }, setup.Queue.Played);

        await setup.TickAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(new[] { "start", "half" }, setup.Queue.Played);

        await setup.TickAsync(TimeSpan.FromSeconds(50));
        Assert.Equal(new[] { "start", "half", "ten" }, setup.Queue.Played);

        await setup.TickAsync(TimeSpan.FromSeconds(10));
        setup.EndVote(vote, CueOutcome.Failed);
        Assert.Equal(new[] { "start", "half", "ten", "failed", "any" }, setup.Queue.Played);
    },
        Cue("start", CueEvent.SkipVote, CueAnchor.Start),
        Cue("half", CueEvent.SkipVote, CueAnchor.Percent, percent: 50),
        Cue("ten", CueEvent.SkipVote, CueAnchor.End, "-0:10"),
        Cue("passed", CueEvent.SkipVote, CueAnchor.End, outcome: CueOutcome.Passed),
        Cue("failed", CueEvent.SkipVote, CueAnchor.End, outcome: CueOutcome.Failed),
        Cue("any", CueEvent.SkipVote, CueAnchor.End));

    [Fact]
    public void ACancelledVote_PlaysNothingMore() => Run(async setup =>
    {
        var vote = setup.StartVote(TimeSpan.FromMinutes(2));
        setup.EndVote(vote, CueOutcome.Any, CuePhase.Cancelled);
        await setup.TickAsync(TimeSpan.FromMinutes(5));

        Assert.Empty(setup.Queue.Played);
    },
        Cue("ten", CueEvent.SkipVote, CueAnchor.End, "-0:10"),
        Cue("end", CueEvent.SkipVote, CueAnchor.End));

    [Fact]
    public void AChangedFile_PlansTheRest_WithoutRepeatingWhatHasPassed() => Run(async setup =>
    {
        setup.StartVideo(TenMinutes);
        await setup.PlayToAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(new[] { "start" }, setup.Queue.Played);

        setup.Config.Use(
            Cue("start", CueEvent.Video, CueAnchor.Start),
            Cue("new start", CueEvent.Video, CueAnchor.Start),
            Cue("passed", CueEvent.Video, CueAnchor.Start, "0:30"),
            Cue("two", CueEvent.Video, CueAnchor.Start, "2:00"));
        await setup.PlayToAsync(TimeSpan.FromSeconds(121));
        Assert.Equal(new[] { "start", "two" }, setup.Queue.Played);

        // Saved again: still once.
        setup.Config.Use(Cue("two", CueEvent.Video, CueAnchor.Start, "2:05"));
        await setup.PlayToAsync(TimeSpan.FromSeconds(130));
        Assert.Equal(new[] { "start", "two" }, setup.Queue.Played);
    },
        Cue("start", CueEvent.Video, CueAnchor.Start),
        Cue("removed", CueEvent.Video, CueAnchor.Start, "1:30"));

    [Fact]
    public void AChangedFile_KeepsWhatWaitsAfterAnEnd() => Run(async setup =>
    {
        var vote = setup.StartVote(TimeSpan.FromMinutes(1));
        setup.EndVote(vote, CueOutcome.Passed);
        await setup.TickAsync(TimeSpan.FromSeconds(5));

        setup.Config.Use(Cue("after", CueEvent.SkipVote, CueAnchor.End, "0:10"));
        await setup.TickAsync(TimeSpan.FromSeconds(4));
        Assert.Empty(setup.Queue.Played);
        await setup.TickAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(new[] { "after" }, setup.Queue.Played);
    }, Cue("after", CueEvent.SkipVote, CueAnchor.End, "0:10"));

    [Fact]
    public void EveryRunOfAnEvent_PlaysItsCuesAgain() => Run(setup =>
    {
        setup.StartVideo(TenMinutes);
        setup.EndVideo();
        setup.StartVideo(TenMinutes);

        Assert.Equal(new[] { "start", "start" }, setup.Queue.Played);
        return Task.CompletedTask;
    }, Cue("start", CueEvent.Video, CueAnchor.Start));
}

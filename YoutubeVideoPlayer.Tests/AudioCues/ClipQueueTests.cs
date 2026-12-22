using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using YouTubeVideoPlayer.AudioCues;
using YouTubeVideoPlayer.Playback;

namespace YouTubeVideoPlayer.Tests.AudioCues;

/// <summary>How due cues play: one at a time, faded, with the video's sound lowered meanwhile.</summary>
public class ClipQueueTests
{
    private sealed class FakeClip : IClip
    {
        public double Volume { get; set; }

        public TimeSpan? Length { get; set; } = TimeSpan.FromSeconds(3);

        public TimeSpan Time { get; set; } = TimeSpan.FromMilliseconds(1);

        public bool IsFinished { get; set; }

        public bool Stopped { get; private set; }

        public void Stop() => Stopped = true;
    }

    private sealed class Setup : IDisposable
    {
        public Setup()
        {
            PlayerVolume.Volume.Returns(100);
            Background.BackgroundFactor = 1;
            Config.Defaults.Returns(Defaults);
            Player.Play(Arg.Any<string>(), Arg.Any<double>()).Returns(call =>
            {
                Started.Add((call.ArgAt<string>(0), call.ArgAt<double>(1)));
                Clips.Add(new FakeClip());
                return Clips[^1];
            });
            Queue = new ClipQueue(Log, Player, Background, PlayerVolume, Config, Time);
        }

        public FakeTimeProvider Time { get; } = new();

        public RecordingLog Log { get; } = new();

        public AudioCueDefaults Defaults { get; } = new()
        {
            FadeInMs = 1000, FadeOutMs = 1000, BackgroundVolumePercent = 40, BackgroundFadeOutMs = 1000, ClipDelayMs = 200,
            BackgroundFadeInMs = 2000
        };

        public IClipPlayer Player { get; } = Substitute.For<IClipPlayer>();

        public IBackgroundVolume Background { get; } = Substitute.For<IBackgroundVolume>();

        public IVolumeControl PlayerVolume { get; } = Substitute.For<IVolumeControl>();

        public ICueConfig Config { get; } = Substitute.For<ICueConfig>();

        public ClipQueue Queue { get; }

        public List<(string Path, double Volume)> Started { get; } = new();

        public List<FakeClip> Clips { get; } = new();

        public void Enqueue(params string[] names) => Queue.Enqueue(names.Select((n, i) =>
            new ActiveCue(new AudioCueEntry { Name = n }, n, i, TimeSpan.Zero, n)).ToList());

        /// <summary>Advances the clock in ticks, so the fades run like in the app.</summary>
        public async Task AdvanceAsync(int milliseconds)
        {
            for (var done = 0; done < milliseconds; done += 30)
            {
                // Let every tick run before the clock moves on: a tick reads the time when it runs.
                Time.Advance(TimeSpan.FromMilliseconds(Math.Min(30, milliseconds - done)));
                await Task.Yield();
            }

            await Async.SettleAsync();
        }

        /// <summary>Until the video's sound is down and the pause is over: the first clip has just begun.</summary>
        public Task UntilTheClipStartsAsync() => AdvanceAsync(1200);

        public void Dispose() => Queue.Dispose();
    }

    private static void Run(Func<Setup, Task> test) => UiContext.Run(async () =>
    {
        using var setup = new Setup();
        await test(setup);
    });

    [Fact]
    public void TheVideoGoesDown_ThenAfterAPause_TheClipPlays_ThenTheVideoComesBack() => Run(async setup =>
    {
        setup.Enqueue("a");
        await setup.AdvanceAsync(510);
        Assert.InRange(setup.Background.BackgroundFactor, 0.6, 0.8); // on its way down
        await setup.AdvanceAsync(600);
        Assert.Equal(0.4, setup.Background.BackgroundFactor, 3); // down, and the pause
        Assert.Empty(setup.Started);

        await setup.AdvanceAsync(90);
        Assert.Equal(("a", 0.0), Assert.Single(setup.Started)); // silent first, so it does not start with a click

        await setup.AdvanceAsync(1200);
        var clip = setup.Clips[0];
        Assert.Equal(1, clip.Volume, 3);
        Assert.Equal(0.4, setup.Background.BackgroundFactor, 3);

        clip.Time = TimeSpan.FromMilliseconds(2000); // one second before its end
        await setup.AdvanceAsync(500);
        Assert.InRange(clip.Volume, 0.4, 0.6);
        Assert.Equal(0.4, setup.Background.BackgroundFactor, 3);

        clip.IsFinished = true;
        await setup.AdvanceAsync(1000);
        Assert.True(clip.Stopped);
        Assert.InRange(setup.Background.BackgroundFactor, 0.6, 0.8); // on its way back
        await setup.AdvanceAsync(1200);
        Assert.Equal(1, setup.Background.BackgroundFactor, 3);
    });

    [Fact]
    public void ClipsPlayOneAfterAnother_AndTheVideoStaysDownInBetween() => Run(async setup =>
    {
        setup.Enqueue("a", "b");
        await setup.UntilTheClipStartsAsync();
        Assert.Single(setup.Started);
        Assert.Equal(1, setup.Queue.Waiting);

        setup.Clips[0].IsFinished = true;
        await setup.AdvanceAsync(60);
        Assert.Equal(new[] { "a", "b" }, setup.Started.Select(s => s.Path)); // at once: the video is down already
        Assert.Equal(0.4, setup.Background.BackgroundFactor, 3);
    });

    [Fact]
    public void WithoutLoweringTheVideo_TheClipStartsAtOnce() => Run(setup =>
    {
        setup.Defaults.BackgroundVolumePercent = 100;

        setup.Enqueue("a");

        Assert.Single(setup.Started);
        return Task.CompletedTask;
    });

    [Fact]
    public void ACueThatIsDueWhileTheVideoGoesDown_WaitsItsTurn() => Run(async setup =>
    {
        setup.Enqueue("a");
        await setup.AdvanceAsync(600);
        setup.Enqueue("b");
        await setup.AdvanceAsync(600);

        Assert.Equal("a", Assert.Single(setup.Started).Path);
        Assert.Equal(1, setup.Queue.Waiting);
    });

    /// <summary>Creating the first clip handles waiting window messages, so a tick runs in the middle of it.</summary>
    [Fact]
    public void ATickWhileAClipIsBeingCreated_DoesNotStopTheQueue() => UiContext.Run(async () =>
    {
        var context = new NestingContext(SynchronizationContext.Current!);
        SynchronizationContext.SetSynchronizationContext(context); // the queue's ticks go through it
        using var setup = new Setup();
        SynchronizationContext.SetSynchronizationContext(context.Inner);
        var clip = new FakeClip();
        setup.Player.Play("a", Arg.Any<double>()).Returns(_ =>
        {
            context.RunsAtOnce = true;
            setup.Time.Advance(TimeSpan.FromMilliseconds(30));
            context.RunsAtOnce = false;
            Assert.True(context.Nested > 0);
            return clip;
        });

        setup.Enqueue("a");
        await setup.UntilTheClipStartsAsync();
        await setup.AdvanceAsync(1200);

        Assert.Equal(1, clip.Volume, 3); // it still fades in
        clip.IsFinished = true;
        await setup.AdvanceAsync(2100);
        Assert.Equal(1, setup.Background.BackgroundFactor, 3);
    });

    /// <summary>Passes everything on, but runs it on the spot while <see cref="RunsAtOnce"/> (like a nested message loop).</summary>
    private sealed class NestingContext(SynchronizationContext inner) : SynchronizationContext
    {
        public SynchronizationContext Inner { get; } = inner;

        public bool RunsAtOnce { get; set; }

        public int Nested { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            if (!RunsAtOnce)
            {
                Inner.Post(d, state);
                return;
            }

            Nested++;
            d(state);
        }
    }

    [Fact]
    public void WhenTheOnlyClipCannotStart_TheVideoComesBack() => Run(async setup =>
    {
        setup.Player.Play("broken", Arg.Any<double>()).Throws(new InvalidOperationException("no"));
        setup.Enqueue("broken");
        await setup.UntilTheClipStartsAsync();
        Assert.Contains("\"broken\" could not be played", setup.Log.Content);

        await setup.AdvanceAsync(2100);
        Assert.Equal(1, setup.Background.BackgroundFactor, 3);
    });

    [Fact]
    public void AClipThatWaitedTooLong_IsDropped() => Run(async setup =>
    {
        setup.Enqueue("a", "late");
        await setup.AdvanceAsync(11_000);
        setup.Enqueue("in time");
        setup.Clips[0].IsFinished = true;
        await setup.AdvanceAsync(60);

        Assert.Equal(new[] { "a", "in time" }, setup.Started.Select(s => s.Path));
        Assert.Contains("\"late\" dropped", setup.Log.Content);
    });

    [Fact]
    public void TheClipFollowsThePlayersVolumeAndMute() => Run(async setup =>
    {
        setup.Enqueue("a");
        await setup.UntilTheClipStartsAsync();
        await setup.AdvanceAsync(1200); // faded in

        setup.PlayerVolume.Volume.Returns(50);
        await setup.AdvanceAsync(60);
        Assert.Equal(0.5, setup.Clips[0].Volume, 3);

        setup.PlayerVolume.IsMuted.Returns(true);
        await setup.AdvanceAsync(60);
        Assert.Equal(0, setup.Clips[0].Volume);
    });

    [Fact]
    public void AClipThatCannotStart_DoesNotHoldUpTheRest() => Run(async setup =>
    {
        setup.Player.Play("broken", Arg.Any<double>()).Throws(new InvalidOperationException("no"));
        setup.Enqueue("broken", "stuck", "next");
        await setup.UntilTheClipStartsAsync();
        Assert.Equal("stuck", Assert.Single(setup.Started).Path);

        setup.Defaults.MaxQueueDelaySeconds = 60;
        setup.Clips[0].Time = TimeSpan.Zero; // never begins
        await setup.AdvanceAsync(10_100);
        Assert.True(setup.Clips[0].Stopped);
        Assert.Equal("next", setup.Started[^1].Path);
    });

    [Fact]
    public void Dispose_StopsTheClip_AndGivesTheVideoItsSoundBack() => Run(async setup =>
    {
        setup.Enqueue("a", "b");
        await setup.UntilTheClipStartsAsync();

        setup.Queue.Dispose();

        Assert.True(setup.Clips[0].Stopped);
        Assert.Equal(1, setup.Background.BackgroundFactor);
        Assert.Single(setup.Started);
    });
}

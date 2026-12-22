using Microsoft.Extensions.Time.Testing;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.Tests.AudioCues;

/// <summary>The running player follows <c>audiocues.json</c>.</summary>
public class AudioCueConfigWatcherTests
{
    private sealed class Setup : IDisposable
    {
        private readonly TempDirectory _folder = new();

        public Setup(params AudioCueEntry[] cues)
        {
            Paths = new AudioCuePaths(_folder.Path);
            Store = new AudioCueFile(Log, Paths.ConfigFile);
            File.WriteAllText(_folder.File("a.mp3"), "x");
            if (cues.Length > 0)
                Save(cues);
            Watcher = new AudioCueConfigWatcher(Log, Store, Paths, Time);
            Watcher.Changed += (_, _) => Changes++;
        }

        public FakeTimeProvider Time { get; } = new();

        public RecordingLog Log { get; } = new();

        public AudioCuePaths Paths { get; }

        public AudioCueFile Store { get; }

        public AudioCueConfigWatcher Watcher { get; }

        public int Changes { get; private set; }

        public string[] Names => Watcher.Cues.Select(c => c.Name).ToArray();

        public void Save(params AudioCueEntry[] cues)
        {
            var settings = new AudioCueSettings();
            settings.Cues.AddRange(cues);
            Store.Save(settings);
        }

        public void Dispose()
        {
            Watcher.Dispose();
            _folder.Dispose();
        }
    }

    private static AudioCueEntry Cue(string name, string file = "a.mp3", string id = "") => new() { Id = id, Name = name, File = file };

    [Fact]
    public void AChange_IsPickedUpByTheTimer() => UiContext.Run(async () =>
    {
        using var setup = new Setup(Cue("one"));
        setup.Watcher.Start();
        Assert.Equal(new[] { "one" }, setup.Names);

        setup.Time.Advance(AudioCueConfigWatcher.CheckInterval);
        await Async.SettleAsync();
        Assert.Equal(0, setup.Changes); // not touched

        setup.Save(Cue("one"), Cue("two"));
        setup.Time.Advance(AudioCueConfigWatcher.CheckInterval);
        await Async.WaitUntilAsync(() => setup.Changes == 1);
        Assert.Equal(new[] { "one", "two" }, setup.Names);
    });

    [Fact]
    public void WithoutAFile_OneIsCreated_AndItsCreationIsNoChange() => UiContext.Run(async () =>
    {
        using var setup = new Setup();
        setup.Watcher.Start();
        await setup.Watcher.CheckAsync();

        Assert.True(File.Exists(setup.Paths.ConfigFile));
        Assert.Empty(setup.Watcher.Cues);
        Assert.Equal(0, setup.Changes);
    });

    [Fact]
    public void ABrokenFile_KeepsTheCues_UntilItIsRepaired() => UiContext.Run(async () =>
    {
        using var setup = new Setup(Cue("one"));
        setup.Watcher.Start();

        File.WriteAllText(setup.Paths.ConfigFile, "{ half");
        await setup.Watcher.CheckAsync();
        Assert.Equal(new[] { "one" }, setup.Names);
        Assert.Contains("could not be read", setup.Log.Content);

        setup.Save(Cue("repaired"));
        await setup.Watcher.CheckAsync();
        Assert.Equal(new[] { "repaired" }, setup.Names);
    });

    [Fact]
    public void OnlyCuesThatCanPlay_AreActive_AndTheLogSaysWhy() => UiContext.Run(() =>
    {
        var off = Cue("off");
        off.Enabled = false;
        using var setup = new Setup(Cue("good"), Cue("no file", "missing.mp3"), off);
        setup.Watcher.Start();

        Assert.Equal(new[] { "good" }, setup.Names);
        Assert.Contains("Cue \"no file\" is not played", setup.Log.Content);
        Assert.DoesNotContain("\"off\"", setup.Log.Content);
        return Task.CompletedTask;
    });

    [Fact]
    public void CuesWithTheSameId_StayApart() => UiContext.Run(() =>
    {
        using var setup = new Setup(Cue("one", id: "x"), Cue("copy", id: "x"), Cue("none"), Cue("none either"));
        setup.Watcher.Start();

        Assert.Equal(4, setup.Watcher.Cues.Select(c => c.Key).Distinct().Count());
        return Task.CompletedTask;
    });

    [Fact]
    public void TheMasterSwitch_TurnsAllCuesOff() => UiContext.Run(() =>
    {
        using var setup = new Setup();
        var settings = new AudioCueSettings { Enabled = false };
        settings.Cues.Add(Cue("one"));
        setup.Store.Save(settings);
        setup.Watcher.Start();

        Assert.Empty(setup.Watcher.Cues);
        return Task.CompletedTask;
    });
}

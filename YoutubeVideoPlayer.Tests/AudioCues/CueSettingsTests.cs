using Newtonsoft.Json.Linq;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.Tests.AudioCues;

/// <summary>The model that the player and the editor share: times, events, rules and the file.</summary>
public class CueSettingsTests
{
    [Theory]
    [InlineData("0:30", 30)]
    [InlineData("-5:00", -300)]
    [InlineData("+1:02:03", 3723)]
    [InlineData("90", 90)]
    [InlineData("-2.5", -2.5)]
    [InlineData("", 0)]
    [InlineData(null, 0)]
    public void Offset_IsRead(string? text, double seconds)
    {
        Assert.True(CueOffset.TryParse(text, out var offset));
        Assert.Equal(seconds, offset.TotalSeconds);
    }

    [Theory]
    [InlineData("soon")]
    [InlineData("-")]
    [InlineData("1:60")]
    [InlineData("1:60:00")]
    [InlineData("1:2:3:4")]
    [InlineData("1:-5")]
    [InlineData("99:00:00")]
    public void Offset_RefusesWhatIsNoTime(string text) => Assert.False(CueOffset.TryParse(text, out _));

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(-300, "-5:00")]
    [InlineData(3723, "1:02:03")]
    public void Offset_IsWrittenAsItIsRead(int seconds, string text)
    {
        Assert.Equal(text, CueOffset.Format(TimeSpan.FromSeconds(seconds)));
        Assert.True(CueOffset.TryParse(text, out var back));
        Assert.Equal(seconds, back.TotalSeconds);
    }

    [Fact]
    public void Catalog_DescribesEveryEvent()
    {
        foreach (var cueEvent in Enum.GetValues<CueEvent>())
        {
            var info = CueEventCatalog.Get(cueEvent);
            Assert.False(string.IsNullOrWhiteSpace(info.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(info.Description));
            Assert.True(info.Supports(CueAnchor.Start));
            // A share of the length needs a length.
            Assert.True(info.KnowsLength || !info.Supports(CueAnchor.Percent));
        }

        Assert.Equal(Enum.GetValues<CueEvent>().Length, CueEventCatalog.All.Count);
    }

    [Theory]
    [InlineData(CueEvent.Video, CueAnchor.End, "-5:00", null, CueOutcome.Any, null)]
    [InlineData(CueEvent.Video, CueAnchor.Percent, "0:00", 50.0, CueOutcome.Any, null)]
    [InlineData(CueEvent.SkipVote, CueAnchor.End, "0:00", null, CueOutcome.Passed, null)]
    [InlineData(CueEvent.NowPlayingCard, CueAnchor.End, "0:05", null, CueOutcome.Any, null)]
    [InlineData(CueEvent.Video, CueAnchor.Start, "-0:05", null, CueOutcome.Any, "before the start")]
    [InlineData(CueEvent.Video, CueAnchor.Start, "later", null, CueOutcome.Any, "not a time")]
    [InlineData(CueEvent.Video, CueAnchor.Percent, "0:00", null, CueOutcome.Any, "between 0 and 100")]
    [InlineData(CueEvent.Video, CueAnchor.Percent, "0:00", 101.0, CueOutcome.Any, "between 0 and 100")]
    [InlineData(CueEvent.Video, CueAnchor.End, "0:00", null, CueOutcome.Passed, "no result")]
    [InlineData(CueEvent.SkipVote, CueAnchor.Start, "0:00", null, CueOutcome.Passed, "only known at the end")]
    [InlineData(CueEvent.NowPlayingCard, CueAnchor.End, "-0:05", null, CueOutcome.Any, "not known in advance")]
    [InlineData(CueEvent.MainChannelLive, CueAnchor.End, "0:00", null, CueOutcome.Any, "has no end")]
    public void Validator_SaysWhatIsWrong(
        CueEvent cueEvent, CueAnchor anchor, string offset, double? percent, CueOutcome outcome, string? problem)
    {
        var entry = new AudioCueEntry
        {
            Event = cueEvent, Anchor = anchor, Offset = offset, Percent = percent, Outcome = outcome, File = "a.mp3"
        };

        var problems = AudioCueValidator.Validate(entry);

        if (problem == null)
            Assert.Empty(problems);
        else
            Assert.Contains(problem, Assert.Single(problems));
    }

    [Fact]
    public void Validator_ChecksTheFileAndTheRanges()
    {
        using var folder = new TempDirectory();
        var paths = new AudioCuePaths(folder.Path);
        File.WriteAllText(folder.File("a.mp3"), "x");

        Assert.Empty(AudioCueValidator.Validate(new AudioCueEntry { File = "a.mp3" }, paths));
        Assert.Contains("does not exist", Assert.Single(AudioCueValidator.Validate(new AudioCueEntry { File = "b.mp3" }, paths)));
        Assert.Contains("No audio file", Assert.Single(AudioCueValidator.Validate(new AudioCueEntry(), paths)));
        Assert.Equal(2, AudioCueValidator.Validate(new AudioCueEntry { File = "a.mp3", Volume = 101, FadeInMs = -1 }, paths).Count);
    }

    [Fact]
    public void EffectiveCue_TakesTheEntrysOwnValues_AndTheDefaultsForTheRest()
    {
        var defaults = new AudioCueDefaults { Volume = 80, FadeInMs = 100, BackgroundVolumePercent = 40, FollowPlayerVolume = false };

        var cue = EffectiveCue.Resolve(new AudioCueEntry { Volume = 50, FadeInMs = 0 }, defaults);

        Assert.Equal(0.5, cue.Volume);
        Assert.Equal(TimeSpan.Zero, cue.FadeIn); // an own 0 is not "no value"
        Assert.Equal(0.4, cue.BackgroundFactor);
        Assert.Equal(TimeSpan.FromMilliseconds(500), cue.FadeOut);
        Assert.False(cue.FollowPlayerVolume);
    }

    [Theory]
    [InlineData(CueEvent.Video, CueAnchor.Start, "0:00", "At the start")]
    [InlineData(CueEvent.Video, CueAnchor.End, "-5:00", "5:00 before the end")]
    [InlineData(CueEvent.Video, CueAnchor.End, "0:10", "0:10 after the end")]
    [InlineData(CueEvent.PlaylistChanged, CueAnchor.Start, "0:00", "When it happens")]
    public void Timing_InWords(CueEvent cueEvent, CueAnchor anchor, string offset, string text) =>
        Assert.Equal(text, CueTimingText.Describe(new AudioCueEntry { Event = cueEvent, Anchor = anchor, Offset = offset }));

    [Fact]
    public void Paths_AreStoredRelativeToTheAppFolder()
    {
        using var folder = new TempDirectory();
        var paths = new AudioCuePaths(folder.Path);
        var clip = Path.Combine(paths.CueFolder, "a.mp3");

        Assert.Equal("AudioCues/a.mp3", paths.ToStored(clip));
        Assert.Equal(clip, paths.Resolve("AudioCues/a.mp3"));
        Assert.True(paths.IsInCueFolder(clip));
        Assert.False(paths.IsInCueFolder(folder.File("a.mp3")));

        var elsewhere = Path.Combine(Path.GetTempPath(), "elsewhere.mp3");
        Assert.Equal(elsewhere, paths.ToStored(elsewhere));
        Assert.Equal(elsewhere, paths.Resolve(elsewhere));
    }

    [Fact]
    public void File_IsCreatedWithDefaults_AndReadBack()
    {
        using var folder = new TempDirectory();
        var file = new AudioCueFile(TestLog.Null, folder.File("audiocues.json"));

        Assert.Empty(file.Load().Settings!.Cues);
        Assert.True(File.Exists(file.Path));

        var settings = new AudioCueSettings();
        settings.Cues.Add(new AudioCueEntry
        {
            Id = "x", Event = CueEvent.SkipVote, Anchor = CueAnchor.End, Outcome = CueOutcome.Passed, File = "a.mp3", FadeInMs = 0
        });
        file.Save(settings);

        var json = JObject.Parse(File.ReadAllText(file.Path));
        Assert.Equal("skipVote", (string?)json["cues"]![0]!["event"]);
        Assert.Equal("end", (string?)json["cues"]![0]!["anchor"]);
        Assert.Equal(JTokenType.Null, json["cues"]![0]!["volume"]!.Type); // shown, so it can be set by hand

        var cue = Assert.Single(file.Load().Settings!.Cues);
        Assert.Equal(CueOutcome.Passed, cue.Outcome);
        Assert.Equal(0, cue.FadeInMs);
        Assert.Null(cue.Volume);
    }

    [Fact]
    public void File_LeavesOutWhatCannotBeRead_AndIsNotRewritten()
    {
        using var folder = new TempDirectory();
        var file = new AudioCueFile(TestLog.Null, folder.File("audiocues.json"));
        const string text = """
            { "defaults": { "volume": 500 }, "cues": [
              { "event": "video", "file": "a.mp3" }, { "event": "nonsense" }, 7, { "event": "autoVote", "file": "b.mp3" } ] }
            """;
        File.WriteAllText(file.Path, text);

        var result = file.Load();

        Assert.Equal(new[] { "a.mp3", "b.mp3" }, result.Settings!.Cues.Select(c => c.File));
        Assert.Equal(2, result.Problems.Count);
        Assert.Equal(100, result.Settings.Defaults.Volume); // clamped
        Assert.Equal(300, result.Settings.Defaults.FadeInMs); // missing
        Assert.Equal(text, File.ReadAllText(file.Path));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("[]")]
    public void File_ThatIsNoSettings_GivesAnError_AndStays(string text)
    {
        using var folder = new TempDirectory();
        var file = new AudioCueFile(TestLog.Null, folder.File("audiocues.json"));
        File.WriteAllText(file.Path, text);

        var result = file.Load();

        Assert.Null(result.Settings);
        Assert.NotNull(result.Error);
        Assert.Equal(text, File.ReadAllText(file.Path));
    }

    [Fact]
    public void File_OfANewerVersion_IsMarked()
    {
        using var folder = new TempDirectory();
        var file = new AudioCueFile(TestLog.Null, folder.File("audiocues.json"));
        File.WriteAllText(file.Path, """{ "version": 99 }""");

        Assert.True(file.Load().IsNewerVersion);
    }

    [Fact]
    public void ExampleFile_IsValid()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "audiocues.example.json");
        var result = new AudioCueFile(TestLog.Null, path).Load();

        Assert.Empty(result.Problems);
        Assert.NotEmpty(result.Settings!.Cues);
        Assert.All(result.Settings.Cues, c => Assert.Empty(AudioCueValidator.Validate(c)));
        // It shows every setting there is.
        Assert.Equal(
            AudioCueFile.ToJson(result.Settings).ToString(), JObject.Parse(File.ReadAllText(path)).ToString());
    }

    [Theory]
    [InlineData("99999999999")]
    [InlineData("99999999999999999999999999")]
    public void AHugeVersion_IsANewerFile_AndNoException(string version)
    {
        using var folder = new TempDirectory();
        var path = folder.File("audiocues.json");
        File.WriteAllText(path, $"{{ \"version\": {version}, \"cues\": [ {{ \"name\": \"a\" }} ] }}");

        var result = new AudioCueFile(TestLog.Null, path).Load();

        Assert.True(result.IsNewerVersion);
        Assert.Equal("a", Assert.Single(result.Settings!.Cues).Name);
    }

    /// <summary>The validator, the clamping and the editor only know the settings in the table.</summary>
    [Fact]
    public void EveryOverrideOfACue_HasARowInTheTable_AndADefault()
    {
        var overrides = typeof(AudioCueEntry).GetProperties().Where(p => p.PropertyType == typeof(int?)).ToList();

        Assert.Equal(overrides.Count, SoundSetting.All.Count);
        foreach (var property in overrides)
        {
            var entry = new AudioCueEntry();
            property.SetValue(entry, -1);
            var setting = Assert.Single(SoundSetting.All, s => s.Get(entry) == -1);
            Assert.Contains(AudioCueValidator.Validate(entry), p => p.StartsWith($"The {setting.Name} must be"));

            var defaults = new AudioCueDefaults();
            setting.SetDefault(defaults, 7);
            Assert.Equal(7, typeof(AudioCueDefaults).GetProperty(property.Name)!.GetValue(defaults));
            Assert.Equal(7, setting.GetDefault(defaults));
        }
    }

    [Fact]
    public void HugeNumbers_AreProblems_AndNoException()
    {
        using var folder = new TempDirectory();
        var path = folder.File("audiocues.json");
        File.WriteAllText(path, """
            {
              "version": 1,
              "defaults": { "fadeInMs": 99999999999 },
              "cues": [ { "name": "bad", "volume": 99999999999 }, { "name": "good" } ]
            }
            """);

        var result = new AudioCueFile(TestLog.Null, path).Load();

        Assert.Equal(2, result.Problems.Count);
        Assert.Equal("good", Assert.Single(result.Settings!.Cues).Name);
        Assert.Equal(new AudioCueDefaults().FadeInMs, result.Settings.Defaults.FadeInMs);
    }
}

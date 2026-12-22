using YouTubeVideoPlayer.Tests.TestSupport;
using YouTubeVideoPlayer.Twitch;

namespace YouTubeVideoPlayer.Tests.Twitch;

public class TwitchSettingsTests
{
    private static TwitchSettings? LoadFrom(string json)
    {
        using var dir = new TempDirectory();
        File.WriteAllText(dir.File(TwitchSettings.FileName), json);
        return TwitchSettings.Load(TestLog.Null, dir.Path);
    }

    /// <summary>A current file with only the given sections.</summary>
    private static TwitchSettings LoadCurrent(string body) => LoadFrom($"{{ \"version\": 3, {body} }}")!;

    [Fact]
    public void Load_WithoutFile_ReturnsNull()
    {
        using var dir = new TempDirectory();

        Assert.Null(TwitchSettings.Load(TestLog.Null, dir.Path));
    }

    [Theory]
    [InlineData("{ nope")]
    [InlineData("[ 1, 2 ]")]
    [InlineData("{ \"version\": 2, \"signIn\": 5 }")]
    public void Load_WithInvalidContent_ReturnsNull(string json)
    {
        Assert.Null(LoadFrom(json));
    }

    [Fact]
    public void Load_NormalizesNamesAndPrivilegedUsers()
    {
        var settings = LoadCurrent("""
            "signIn": { "clientId": "  cid  ", "botLogin": "  LobosBot ", "oauthToken": "  oauth:abc " },
            "vodChannel": " #LobosJrTv ",
            "mainChannel": " #LobosJr ",
            "privilegedUsers": [ " @Carsten ", "", "12345", "   " ]
            """);

        Assert.Equal("cid", settings.SignIn.ClientId);
        Assert.Equal("lobosbot", settings.SignIn.BotLogin);
        Assert.Equal("oauth:abc", settings.SignIn.OAuthToken);
        Assert.Equal("lobosjrtv", settings.VodChannel);
        Assert.Equal("lobosjr", settings.MainChannel);
        Assert.Equal(new[] { "carsten", "12345" }, settings.PrivilegedUsers);
    }

    [Fact]
    public void Load_UsesDefaultsForMissingValues()
    {
        var settings = LoadCurrent("\"vodChannel\": \"c\", \"privilegedUsers\": null, \"signIn\": null, \"voteSkip\": null");

        Assert.True(settings.Enabled);
        Assert.Equal(TwitchSettingsMigration.CurrentVersion, settings.Version);
        Assert.Equal(string.Empty, settings.SignIn.ClientId);
        Assert.Empty(settings.PrivilegedUsers);

        var c = settings.CommandCooldownSeconds;
        Assert.Equal(3, c.PlaybackControl);
        Assert.Equal(5, c.Current);
        Assert.Equal(5, c.Playlist);
        Assert.Equal(5, c.VoteSkip);
        Assert.Equal(30, c.VoteInfo);
        Assert.Equal(3, c.Shuffle);
        Assert.Equal(3, c.PlaylistShuffle);
        Assert.Equal(5, c.AutoVote);
        Assert.Equal(5, c.Token);
        Assert.Equal(5, c.VodCommands);
        Assert.Equal(5, c.ModVodCommands);
        Assert.Equal(5, c.CommandHelp);

        Assert.Equal(120, settings.ForceVoteSkip.DurationSeconds);
        Assert.Equal(45, settings.Revote.DurationSeconds);
        Assert.Equal(400, settings.AutoVote.LeadTimeSeconds);
        Assert.Equal(300, settings.AutoVote.DurationSeconds);
        Assert.Equal(120, settings.VoteSkip.DurationSeconds);
        Assert.Equal(65, settings.VoteSkip.RequiredPercent);
        Assert.Equal(30, settings.VoteSkip.CooldownMinutes);
        Assert.Equal(60, settings.VoteSkip.UserCooldownMinutes);
        Assert.Equal(120, settings.VoteSkip.NextVideoVoteDurationSeconds);
        Assert.Equal(60, settings.ChatterAverage.WindowMinutes);
        Assert.Equal(5, settings.ChatterAverage.BucketMinutes);
    }

    [Theory]
    [InlineData("voteSkip", "cooldownMinutes", 0, 1)]
    [InlineData("voteSkip", "cooldownMinutes", 45, 45)]
    [InlineData("voteSkip", "cooldownMinutes", 99999, 1440)]
    [InlineData("voteSkip", "userCooldownMinutes", -1, 0)]
    [InlineData("voteSkip", "userCooldownMinutes", 0, 0)]
    [InlineData("voteSkip", "userCooldownMinutes", 90, 90)]
    [InlineData("voteSkip", "userCooldownMinutes", 99999, 1440)]
    [InlineData("voteSkip", "requiredPercent", 0, 1)]
    [InlineData("voteSkip", "requiredPercent", 50, 50)]
    [InlineData("voteSkip", "requiredPercent", 150, 100)]
    [InlineData("voteSkip", "durationSeconds", 1, 15)]
    [InlineData("voteSkip", "durationSeconds", 90, 90)]
    [InlineData("voteSkip", "durationSeconds", 99999, 600)]
    [InlineData("chatterAverage", "windowMinutes", 1, 5)]
    [InlineData("chatterAverage", "windowMinutes", 30, 30)]
    [InlineData("chatterAverage", "windowMinutes", 99999, 1440)]
    [InlineData("forceVoteSkip", "durationSeconds", 1, 15)]
    [InlineData("forceVoteSkip", "durationSeconds", 120, 120)]
    [InlineData("forceVoteSkip", "durationSeconds", 99999, 1800)]
    [InlineData("revote", "durationSeconds", 1, 15)]
    [InlineData("revote", "durationSeconds", 30, 30)]
    [InlineData("revote", "durationSeconds", 99999, 600)]
    [InlineData("autoVote", "durationSeconds", 1, 15)]
    [InlineData("autoVote", "durationSeconds", 90, 90)]
    [InlineData("autoVote", "durationSeconds", 99999, 1800)]
    [InlineData("voteSkip", "nextVideoVoteDurationSeconds", 1, 15)]
    [InlineData("voteSkip", "nextVideoVoteDurationSeconds", 90, 90)]
    [InlineData("voteSkip", "nextVideoVoteDurationSeconds", 99999, 1800)]
    [InlineData("autoVote", "leadTimeSeconds", 1, 60)]
    [InlineData("autoVote", "leadTimeSeconds", 420, 420)]
    [InlineData("autoVote", "leadTimeSeconds", 99999, 3600)]
    [InlineData("commandCooldownSeconds", "voteInfo", 5, 30)]
    [InlineData("commandCooldownSeconds", "voteInfo", 45, 45)]
    [InlineData("commandCooldownSeconds", "voteInfo", 99999, 3600)]
    [InlineData("commandCooldownSeconds", "current", -5, 0)]
    [InlineData("commandCooldownSeconds", "current", 0, 0)]
    [InlineData("commandCooldownSeconds", "current", 99999, 3600)]
    [InlineData("commandCooldownSeconds", "playbackControl", 99999, 3600)]
    public void Load_ClampsTheNumbers(string section, string key, int configured, int expected)
    {
        var settings = LoadCurrent($"\"{section}\": {{ \"{key}\": {configured} }}");
        var value = (section, key) switch
        {
            ("voteSkip", "cooldownMinutes") => settings.VoteSkip.CooldownMinutes,
            ("voteSkip", "userCooldownMinutes") => settings.VoteSkip.UserCooldownMinutes,
            ("voteSkip", "requiredPercent") => settings.VoteSkip.RequiredPercent,
            ("voteSkip", "durationSeconds") => settings.VoteSkip.DurationSeconds,
            ("voteSkip", "nextVideoVoteDurationSeconds") => settings.VoteSkip.NextVideoVoteDurationSeconds,
            ("chatterAverage", "windowMinutes") => settings.ChatterAverage.WindowMinutes,
            ("revote", _) => settings.Revote.DurationSeconds,
            ("forceVoteSkip", _) => settings.ForceVoteSkip.DurationSeconds,
            ("autoVote", "durationSeconds") => settings.AutoVote.DurationSeconds,
            ("autoVote", _) => settings.AutoVote.LeadTimeSeconds,
            (_, "voteInfo") => settings.CommandCooldownSeconds.VoteInfo,
            (_, "current") => settings.CommandCooldownSeconds.Current,
            _ => settings.CommandCooldownSeconds.PlaybackControl
        };

        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData(60, 0, 1)]
    [InlineData(60, 10, 10)]
    [InlineData(60, 999, 60)]   // never more than an hour
    [InlineData(20, 30, 20)]    // never longer than the window
    public void Load_ClampsTheBucketLength(int window, int bucket, int expected)
    {
        var settings = LoadCurrent($"\"chatterAverage\": {{ \"windowMinutes\": {window}, \"bucketMinutes\": {bucket} }}");

        Assert.Equal(expected, settings.ChatterAverage.BucketMinutes);
    }

    [Theory]
    [InlineData(true, "cid", "", "", "chan", true, true)]       // app sign-in
    [InlineData(true, "", "bot", "oauth:x", "chan", true, false)] // manual token
    [InlineData(true, "", "bot", "", "chan", false, false)]      // manual token missing
    [InlineData(true, "", "", "oauth:x", "chan", false, false)]  // bot name missing
    [InlineData(true, "cid", "", "", "", false, true)]           // channel missing
    [InlineData(false, "cid", "bot", "oauth:x", "chan", false, true)] // disabled
    public void IsComplete_And_UsesAppSignIn(bool enabled, string clientId, string bot, string token, string channel,
        bool complete, bool appSignIn)
    {
        var settings = new TwitchSettings
        {
            Enabled = enabled,
            VodChannel = channel,
            SignIn = { ClientId = clientId, BotLogin = bot, OAuthToken = token }
        };

        Assert.Equal(complete, settings.IsComplete);
        Assert.Equal(appSignIn, settings.UsesAppSignIn);
    }

    [Fact]
    public void ExampleSettingsFile_IsValidAndComplete_AndCurrent()
    {
        var example = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "YoutubeVideoPlayer", "twitchsettings.example.json");
        using var dir = new TempDirectory();
        var path = dir.File(TwitchSettings.FileName);
        File.Copy(example, path);
        var before = File.ReadAllBytes(path);

        var settings = TwitchSettings.Load(TestLog.Null, dir.Path)!;

        Assert.True(settings.IsComplete);
        Assert.True(settings.UsesAppSignIn);
        Assert.Equal(2, settings.PrivilegedUsers.Count);
        Assert.Equal(400, settings.AutoVote.LeadTimeSeconds);
        Assert.Equal(300, settings.AutoVote.DurationSeconds);
        Assert.Equal(120, settings.VoteSkip.DurationSeconds);
        Assert.Equal(65, settings.VoteSkip.RequiredPercent);
        Assert.Equal(45, settings.Revote.DurationSeconds);
        Assert.Equal(120, settings.VoteSkip.NextVideoVoteDurationSeconds);
        Assert.Equal(before, File.ReadAllBytes(path)); // current and complete: nothing to migrate or to add
        Assert.Single(Directory.GetFiles(dir.Path));
    }

    // ----- Migration of an older file on disk -----

    private const string Version1File = """
        {
          "enabled": true,
          "clientId": "cid",
          "botUsername": "LobosBot",
          "oAuthToken": "",
          "channel": "lobosjr",
          "otherCommandsCooldownSeconds": 7,
          "currentCooldownSeconds": 11,
          "skipCooldownSeconds": 4,
          "shuffleCooldownSeconds": 6,
          "skipVoteDurationSeconds": 90,
          "autoVoteLeadTimeSeconds": 240,
          "voteSkipDurationSeconds": 45,
          "voteSkipPercent": 60,
          "voteSkipCooldownMinutes": 20,
          "chatterAverageWindowMinutes": 30,
          "chatterAverageBucketMinutes": 3,
          "voteInfoCooldownSeconds": 40,
          "privilegedUsers": [ "carsten" ]
        }
        """;

    [Fact]
    public void Load_MigratesAVersion1File_KeepsTheOriginal_AndWritesTheNewLayout()
    {
        using var dir = new TempDirectory();
        var path = dir.File(TwitchSettings.FileName);
        File.WriteAllText(path, Version1File);
        var original = File.ReadAllBytes(path);

        var settings = TwitchSettings.Load(TestLog.Null, dir.Path)!;

        Assert.Equal(original, File.ReadAllBytes(dir.File("twitchsettings.v1.json.bak")));
        var written = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path));
        Assert.Equal(3, (int)written["version"]!);
        Assert.Equal("LobosBot", (string)written["signIn"]!["botLogin"]!); // values are copied as they were
        Assert.Null(written["botUsername"]);
        Assert.Equal(45, (int)written["revote"]!["durationSeconds"]!); // new in version 2: added with its default
        AssertEverySetting(written);
        AssertMigratedValues(settings);

        // The new file loads to the same settings, without another migration.
        var again = TwitchSettings.Load(TestLog.Null, dir.Path)!;
        AssertMigratedValues(again);
        Assert.Equal(2, Directory.GetFiles(dir.Path).Length);
    }

    /// <summary>Every v1 value of <see cref="Version1File"/> where it belongs now; each command keeps the cooldown it had.</summary>
    private static void AssertMigratedValues(TwitchSettings settings)
    {
        Assert.Equal("cid", settings.SignIn.ClientId);
        Assert.Equal("lobosbot", settings.SignIn.BotLogin);
        Assert.Equal("lobosjr", settings.VodChannel);
        Assert.Equal(new[] { "carsten" }, settings.PrivilegedUsers);

        var c = settings.CommandCooldownSeconds;
        Assert.Equal(4, c.PlaybackControl);  // skipCooldownSeconds
        Assert.Equal(11, c.Current);         // currentCooldownSeconds
        Assert.Equal(11, c.Playlist);
        Assert.Equal(11, c.VoteSkip);
        Assert.Equal(40, c.VoteInfo);
        Assert.Equal(6, c.Shuffle);          // shuffleCooldownSeconds
        Assert.Equal(6, c.PlaylistShuffle);
        Assert.Equal(7, c.AutoVote);         // otherCommandsCooldownSeconds
        Assert.Equal(7, c.Token);
        Assert.Equal(7, c.VodCommands);
        Assert.Equal(7, c.ModVodCommands);
        Assert.Equal(7, c.CommandHelp);

        Assert.Equal(90, settings.ForceVoteSkip.DurationSeconds); // skipVoteDurationSeconds: !forcevoteskip keeps it
        Assert.Equal(45, settings.Revote.DurationSeconds); // new in version 2: no old key, the default
        Assert.Equal(20, settings.VoteSkip.CooldownMinutes);

        // New timings in version 2, whatever version 1 said (240, 45 and 60 there).
        Assert.Equal(400, settings.AutoVote.LeadTimeSeconds);
        Assert.Equal(300, settings.AutoVote.DurationSeconds);
        Assert.Equal(120, settings.VoteSkip.DurationSeconds);
        Assert.Equal(65, settings.VoteSkip.RequiredPercent);
        Assert.Equal(120, settings.VoteSkip.NextVideoVoteDurationSeconds);
        Assert.Equal(30, settings.ChatterAverage.WindowMinutes);
        Assert.Equal(3, settings.ChatterAverage.BucketMinutes);
    }

    [Fact]
    public void Load_NeverReplacesAnEarlierBackup()
    {
        using var dir = new TempDirectory();
        File.WriteAllText(dir.File("twitchsettings.v1.json.bak"), "earlier");
        File.WriteAllText(dir.File(TwitchSettings.FileName), Version1File);

        TwitchSettings.Load(TestLog.Null, dir.Path);

        Assert.Equal("earlier", File.ReadAllText(dir.File("twitchsettings.v1.json.bak")));
        var second = Assert.Single(Directory.GetFiles(dir.Path, "twitchsettings.v1-*.json.bak"));
        Assert.Equal(Version1File, File.ReadAllText(second));
    }

    [Fact]
    public void Load_OfAFileThatCannotBeWritten_UsesTheMigratedSettings_AndLeavesTheFile()
    {
        using var dir = new TempDirectory();
        var path = dir.File(TwitchSettings.FileName);
        File.WriteAllText(path, Version1File);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var settings = TwitchSettings.Load(TestLog.Null, dir.Path)!;

            AssertMigratedValues(settings);
            Assert.Equal(Version1File, File.ReadAllText(path));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public void Load_OfAFileFromANewerVersion_ReadsIt_AndLeavesItAlone()
    {
        using var dir = new TempDirectory();
        var path = dir.File(TwitchSettings.FileName);
        const string json = """{ "version": 99, "vodChannel": "lobosjr", "autoVote": { "leadTimeSeconds": 600 }, "future": true }""";
        File.WriteAllText(path, json);

        var settings = TwitchSettings.Load(TestLog.Null, dir.Path)!;

        Assert.Equal("lobosjr", settings.VodChannel);
        Assert.Equal(600, settings.AutoVote.LeadTimeSeconds);
        Assert.Equal(json, File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(dir.Path));
    }

    [Fact]
    public void Load_MigratesAVersion2File_KeepsTheOriginal_AndTheCooldowns()
    {
        using var dir = new TempDirectory();
        var path = dir.File(TwitchSettings.FileName);
        const string json = """
            {
              "version": 2, "vodChannel": "LobosJr",
              "commandCooldownSeconds": { "current": 9, "shuffleStatus": 8, "toggleShuffle": 1, "toggleAutoVote": 7 }
            }
            """;
        File.WriteAllText(path, json);

        var settings = TwitchSettings.Load(TestLog.Null, dir.Path)!;

        Assert.Equal("lobosjr", settings.VodChannel);
        Assert.Equal(9, settings.CommandCooldownSeconds.Current);
        Assert.Equal(8, settings.CommandCooldownSeconds.Shuffle);
        Assert.Equal(3, settings.CommandCooldownSeconds.PlaylistShuffle); // not in the file: the default
        Assert.Equal(7, settings.CommandCooldownSeconds.AutoVote);
        Assert.Equal(json, File.ReadAllText(dir.File("twitchsettings.v2.json.bak")));
        AssertEverySetting(Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path)));

        TwitchSettings.Load(TestLog.Null, dir.Path);
        Assert.Equal(2, Directory.GetFiles(dir.Path).Length); // migrated once
    }

    /// <summary>The file has every setting the app knows, in the order of the example file.</summary>
    private static void AssertEverySetting(Newtonsoft.Json.Linq.JObject written)
    {
        static IEnumerable<string> Keys(Newtonsoft.Json.Linq.JObject json, string prefix = "") =>
            json.Properties().SelectMany(p => p.Value is Newtonsoft.Json.Linq.JObject section
                ? new[] { prefix + p.Name }.Concat(Keys(section, prefix + p.Name + "."))
                : new[] { prefix + p.Name });

        var defaults = Keys(TwitchSettings.DefaultJson()).ToList();
        Assert.Equal(defaults, Keys(written).Take(defaults.Count));
    }

    [Fact]
    public void Load_OfACurrentFileWithMissingSettings_WritesThemWithTheirDefaults_WithoutABackup()
    {
        using var dir = new TempDirectory();
        var path = dir.File(TwitchSettings.FileName);
        File.WriteAllText(path, """
            { "version": 3, "vodChannel": "LobosJr", "autoVote": { "leadTimeSeconds": 600 }, "_note": "mine" }
            """);

        var settings = TwitchSettings.Load(TestLog.Null, dir.Path)!;

        var written = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path));
        AssertEverySetting(written);
        Assert.Equal("LobosJr", (string)written["vodChannel"]!); // the value as it was
        Assert.Equal("", (string)written["mainChannel"]!); // new: added empty (no check)
        Assert.Equal("lobosjr", settings.VodChannel);
        Assert.Equal(600, (int)written["autoVote"]!["leadTimeSeconds"]!);
        Assert.Equal(300, (int)written["autoVote"]!["durationSeconds"]!);
        Assert.Equal("mine", (string)written["_note"]!);
        Assert.Equal("_note", written.Properties().Last().Name);
        Assert.Equal(600, settings.AutoVote.LeadTimeSeconds);
        Assert.Single(Directory.GetFiles(dir.Path)); // nothing is lost, so no backup

        var before = File.ReadAllBytes(path);
        TwitchSettings.Load(TestLog.Null, dir.Path);
        Assert.Equal(before, File.ReadAllBytes(path)); // complete now: not written again
    }

    [Fact]
    public void Load_OfACurrentFileThatCannotBeWritten_UsesTheDefaults_AndLeavesTheFile()
    {
        using var dir = new TempDirectory();
        var path = dir.File(TwitchSettings.FileName);
        const string json = """{ "version": 3, "vodChannel": "lobosjr" }""";
        File.WriteAllText(path, json);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var settings = TwitchSettings.Load(TestLog.Null, dir.Path)!;

            Assert.Equal(300, settings.AutoVote.DurationSeconds);
            Assert.Equal(json, File.ReadAllText(path));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }
}

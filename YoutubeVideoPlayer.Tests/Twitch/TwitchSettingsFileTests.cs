using Microsoft.Extensions.Time.Testing;
using YouTubeVideoPlayer.Tests.TestSupport;
using YouTubeVideoPlayer.Twitch;
using YouTubeVideoPlayer.Twitch.Voting;

namespace YouTubeVideoPlayer.Tests.Twitch;

public class TwitchSettingsFileTests
{
    /// <summary>A version 1 file (no <c>version</c>): loading it migrates it and keeps a backup.</summary>
    private const string Version1File = """{ "enabled": true, "channel": "examplechannel", "voteSkipCooldownMinutes": 20 }""";

    private static readonly DateTimeOffset Now = new(2026, 12, 21, 14, 30, 5, TimeSpan.Zero);

    [Fact]
    public void Load_OfAnOlderFile_KeepsTheOriginalUnderThePlainBackupName()
    {
        using var dir = new TempDirectory();
        File.WriteAllText(dir.File(TwitchSettings.FileName), Version1File);

        var settings = TwitchSettingsFile.Load(TestLog.Null, dir.Path, new FakeTimeProvider(Now))!;

        Assert.Equal("examplechannel", settings.VodChannel);
        Assert.Equal(Version1File, File.ReadAllText(dir.File("twitchsettings.v1.json.bak")));
        Assert.Empty(Directory.GetFiles(dir.Path, "twitchsettings.v1-*.json.bak"));
    }

    [Fact]
    public void Load_WithAnEarlierBackup_NamesTheNewOneAfterTheLocalTime()
    {
        using var dir = new TempDirectory();
        File.WriteAllText(dir.File("twitchsettings.v1.json.bak"), "earlier");
        File.WriteAllText(dir.File(TwitchSettings.FileName), Version1File);
        var time = new FakeTimeProvider(Now);
        time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2"));

        TwitchSettingsFile.Load(TestLog.Null, dir.Path, time);

        Assert.Equal("earlier", File.ReadAllText(dir.File("twitchsettings.v1.json.bak")));
        Assert.Equal(Version1File, File.ReadAllText(dir.File("twitchsettings.v1-20261221-163005.json.bak")));
    }

    [Fact]
    public void BackupPath_WithoutAnEarlierBackup_IgnoresTheTime()
    {
        using var dir = new TempDirectory();
        var path = dir.File(TwitchSettings.FileName);

        Assert.Equal(dir.File("twitchsettings.v1.json.bak"), TwitchSettingsFile.BackupPath(path, 1, new FakeTimeProvider(Now)));
    }

    [Fact]
    public void TwitchSettingsLoad_ReadsTheSameAsTheFile()
    {
        using var dir = new TempDirectory();
        File.WriteAllText(dir.File(TwitchSettings.FileName),
            """{ "version": 3, "vodChannel": "#ExampleChannel", "voteSkip": { "durationSeconds": 3 } }""");

        var settings = TwitchSettings.Load(TestLog.Null, dir.Path)!;

        Assert.Equal("examplechannel", settings.VodChannel);
        Assert.Equal(TwitchSettings.MinVoteSeconds, settings.VoteSkip.DurationSeconds);
    }

    [Fact]
    public void MinVoteSeconds_IsTheShortestVoteOfTheVoteManager()
    {
        Assert.Equal(TimeSpan.FromSeconds(TwitchSettings.MinVoteSeconds), SkipVoteManager.MinimumDuration);
    }
}

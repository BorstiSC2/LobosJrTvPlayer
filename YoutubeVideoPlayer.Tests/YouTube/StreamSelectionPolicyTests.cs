using YouTubeVideoPlayer.YouTube;

namespace YouTubeVideoPlayer.Tests.YouTube;

/// <summary>The stream choice as data: another policy changes what is preferred, not how the selector works.</summary>
public class StreamSelectionPolicyTests
{
    private static StreamCandidate Video(string url, string codec, int height, long bitrate = 1000) =>
        new(StreamKind.VideoOnly, url, bitrate, codec, height);

    private static StreamCandidate Audio(string url, string language, long bitrate = 128) =>
        new(StreamKind.AudioOnly, url, bitrate, "opus", AudioLanguage: language);

    private static readonly StreamCandidate[] Streams =
    {
        Video("1080-avc", "avc1.640028", 1080),
        Video("1440-vp9", "vp9", 1440),
        Video("720-av1", "av01.0.08M.08", 720),
        Video("720-avc", "avc1.4d401f", 720),
        Audio("audio-en", "en-US"),
        Audio("audio-de", "de", bitrate: 256)
    };

    [Fact]
    public void TheDefault_IsWhatTheAppAlwaysPlayed()
    {
        var policy = StreamSelectionPolicy.Default;

        Assert.Equal(StreamSelector.MaxHeight, policy.MaxHeight);
        Assert.True(policy.AvoidHdr);
        Assert.Equal(new SelectedStreams("1440-vp9", "audio-en"), StreamSelector.Select(Streams));
        Assert.Equal(StreamSelector.Select(Streams), StreamSelector.Select(Streams, policy));
    }

    [Fact]
    public void ALowerLimit_PicksTheTallestStreamUpToIt_ByCodecPreference()
    {
        var policy = StreamSelectionPolicy.Default with { MaxHeight = 720 };

        Assert.Equal("720-avc", StreamSelector.BestVideo(Streams, policy)!.Url);
    }

    [Fact]
    public void AnotherCodecOrder_ChangesTheChoiceAtTheSameHeight()
    {
        var policy = StreamSelectionPolicy.Default with
        {
            MaxHeight = 720,
            CodecPreference = new IReadOnlyList<string>[] { new[] { "av01" }, new[] { "avc1" } }
        };

        Assert.Equal("720-av1", StreamSelector.BestVideo(Streams, policy)!.Url);
        Assert.Equal(0, policy.CodecRank("av01.0.08M.08"));
        Assert.Equal(2, policy.CodecRank("vp9")); // not listed: after all listed ones
        Assert.Equal(2, policy.CodecRank(null));
    }

    [Fact]
    public void AnotherLanguage_IsPreferred_WithOrWithoutARegion()
    {
        var policy = StreamSelectionPolicy.Default with { PreferredAudioLanguages = new[] { "de" } };

        Assert.Equal("audio-de", StreamSelector.BestAudio(Streams, policy)!.Url);
        Assert.True(policy.IsPreferredLanguage("de-AT"));
        Assert.False(policy.IsPreferredLanguage("den"));
        Assert.False(policy.IsPreferredLanguage(null));
    }

    [Theory]
    [InlineData(YouTubeBackend.YoutubeExplode, "YoutubeExplode", "youtubeExplode")]
    [InlineData(YouTubeBackend.YtDlp, "yt-dlp", "ytDlp")]
    public void BackendNames_ComeFromOneTable(YouTubeBackend backend, string displayName, string settingValue)
    {
        Assert.Equal(displayName, backend.DisplayName());
        Assert.Equal(settingValue, backend.SettingValue());
        Assert.Equal(backend, YouTubeBackendNames.Parse(settingValue));
        Assert.Equal(backend, YouTubeBackendNames.Parse(displayName.ToUpperInvariant()));
    }

    [Theory]
    [InlineData("youtube_explode", YouTubeBackend.YoutubeExplode)]
    [InlineData("YT-DLP", YouTubeBackend.YtDlp)]
    [InlineData("something else", null)]
    [InlineData(null, null)]
    public void BackendNames_AreReadForgivingly(string? value, YouTubeBackend? expected) =>
        Assert.Equal(expected, YouTubeBackendNames.Parse(value));
}

using NSubstitute;
using YouTubeVideoPlayer.Playlists;

namespace YouTubeVideoPlayer.Tests.Playlists;

/// <summary>Which video comes next, and which videos a vote offers: <see cref="NextVideoPicker"/> on its own.</summary>
public class NextVideoPickerTests
{
    private static readonly string[] Pool = { "v1", "v2", "v3", "v4", "v5" };

    private static Func<int> Resume(int index) => () => index;

    private static Func<int> NoResume => () => throw new InvalidOperationException("The resume index was not needed here.");

    #region In order

    [Theory]
    [InlineData("v1", "v2")]
    [InlineData("v3", "v4")]
    [InlineData("v5", "v1")] // after the last one the playlist starts over
    public void InOrder_TheNextOneFollowsTheCurrentOne_AndLoops(string current, string expected)
    {
        var picker = new NextVideoPicker(new Random(1));

        Assert.True(picker.TryGetNextVideoId(Pool, shuffled: false, NoResume, current, out var next));
        Assert.Equal(expected, next);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other")] // a video of another playlist (just switched over)
    public void InOrder_WithoutACurrentVideoOfThePool_ItStartsAtTheResumeIndex(string? current)
    {
        var picker = new NextVideoPicker(new Random(1));

        Assert.True(picker.TryGetNextVideoId(Pool, shuffled: false, Resume(3), current, out var next));
        Assert.Equal("v4", next);
    }

    [Fact]
    public void InOrder_TheNextVideosFollowTheCurrentOne_AndLoopWithoutIt()
    {
        var picker = new NextVideoPicker(new Random(1));

        Assert.Equal(new[] { "v5", "v1", "v2" }, picker.GetNextVideoIds(Pool, shuffled: false, NoResume, 3, "v4"));

        // Never longer than the playlist without the current video.
        Assert.Equal(new[] { "v3", "v4", "v5", "v1" }, picker.GetNextVideoIds(Pool, shuffled: false, NoResume, 10, "v2"));
    }

    [Fact]
    public void InOrder_TheNextVideosStartAtTheResumeIndex_WithoutACurrentVideoOfThePool()
    {
        var picker = new NextVideoPicker(new Random(1));

        Assert.Equal(new[] { "v4", "v5", "v1" }, picker.GetNextVideoIds(Pool, shuffled: false, Resume(3), 3, null));
        Assert.Equal(new[] { "v2", "v3" }, picker.GetNextVideoIds(Pool, shuffled: false, Resume(1), 2, "other"));
    }

    [Fact]
    public void InOrder_NoRandomNumberIsUsed()
    {
        var random = Substitute.For<Random>();
        var picker = new NextVideoPicker(random);

        picker.TryGetNextVideoId(Pool, shuffled: false, Resume(0), null, out _);
        picker.GetNextVideoIds(Pool, shuffled: false, Resume(0), 3, "v1");

        Assert.Empty(random.ReceivedCalls());
    }

    #endregion

    #region Shuffled

    [Fact]
    public void Shuffled_NeverPicksTheCurrentVideo_AndReachesAllOthers()
    {
        var picker = new NextVideoPicker(new Random(5));
        var seen = new HashSet<string>();

        for (var i = 0; i < 500; i++)
        {
            Assert.True(picker.TryGetNextVideoId(Pool, shuffled: true, NoResume, "v3", out var next));
            Assert.NotEqual("v3", next);
            seen.Add(next);
        }

        Assert.Equal(new[] { "v1", "v2", "v4", "v5" }, seen.Order());
    }

    [Fact]
    public void Shuffled_ASingleVideo_IsPickedAgain()
    {
        var picker = new NextVideoPicker(new Random(1));

        Assert.True(picker.TryGetNextVideoId(new[] { "only" }, shuffled: true, NoResume, "only", out var next));
        Assert.Equal("only", next);
    }

    [Fact]
    public void AnEmptyPool_HasNoNextVideo()
    {
        var picker = new NextVideoPicker(new Random(1));

        Assert.False(picker.TryGetNextVideoId(Array.Empty<string>(), shuffled: true, NoResume, null, out var next));
        Assert.Null(next);
        Assert.False(picker.TryGetNextVideoId(Array.Empty<string>(), shuffled: false, NoResume, null, out _));
        Assert.Empty(picker.GetNextVideoIds(Array.Empty<string>(), shuffled: true, NoResume, 3, null));
        Assert.Empty(picker.GetNextVideoIds(Array.Empty<string>(), shuffled: false, Resume(0), 3, null));
    }

    [Fact]
    public void Shuffled_TheNextVideos_NeverContainTheCurrentOne_NorTwiceTheSame()
    {
        var picker = new NextVideoPicker(new Random(9));

        for (var i = 0; i < 200; i++)
        {
            var next = picker.GetNextVideoIds(Pool, shuffled: true, NoResume, 3, "v2");

            Assert.Equal(3, next.Count);
            Assert.DoesNotContain("v2", next);
            Assert.Equal(next.Count, next.Distinct().Count());
        }

        // Asked for more than there are: every other video once.
        Assert.Equal(new[] { "v1", "v3", "v4", "v5" }, picker.GetNextVideoIds(Pool, shuffled: true, NoResume, 10, "v2").Order());
    }

    [Fact]
    public void Shuffled_TheSameSeed_GivesTheSamePicks()
    {
        var first = new NextVideoPicker(new Random(42));
        var second = new NextVideoPicker(new Random(42));

        for (var i = 0; i < 20; i++)
        {
            first.TryGetNextVideoId(Pool, shuffled: true, NoResume, "v1", out var a);
            second.TryGetNextVideoId(Pool, shuffled: true, NoResume, "v1", out var b);
            Assert.Equal(a, b);
            Assert.Equal(
                first.GetNextVideoIds(Pool, shuffled: true, NoResume, 3, null),
                second.GetNextVideoIds(Pool, shuffled: true, NoResume, 3, null));
        }
    }

    [Fact]
    public void Shuffled_UsesTheRandomNumbersInTheSameWayAsBefore()
    {
        // The picks of a seeded Random must not change with the refactoring: one Next(count - 1) that skips the current
        // video, one Next(count) without one, and Next(i, length) per position of the partial Fisher-Yates shuffle.
        var picker = new NextVideoPicker(new Random(7));
        var expected = new Random(7);

        picker.TryGetNextVideoId(Pool, shuffled: true, NoResume, "v2", out var skipping);
        var index = expected.Next(Pool.Length - 1);
        Assert.Equal(Pool[index >= 1 ? index + 1 : index], skipping);

        picker.TryGetNextVideoId(Pool, shuffled: true, NoResume, null, out var any);
        Assert.Equal(Pool[expected.Next(Pool.Length)], any);

        var copy = Pool.Where(id => id != "v5").ToArray();
        for (var i = 0; i < 2; i++)
        {
            var j = expected.Next(i, copy.Length);
            (copy[i], copy[j]) = (copy[j], copy[i]);
        }

        Assert.Equal(copy.Take(2), picker.GetNextVideoIds(Pool, shuffled: true, NoResume, 2, "v5"));
    }

    #endregion
}

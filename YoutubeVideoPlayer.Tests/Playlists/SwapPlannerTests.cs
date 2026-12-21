using YouTubeVideoPlayer.Playlists;

namespace YouTubeVideoPlayer.Tests.Playlists;

/// <summary>Which playlist a swap goes to: <see cref="SwapPlanner"/> on its own.</summary>
public class SwapPlannerTests
{
    private static PlaylistInfo Playlist(
        string key, PlaylistLoadState state = PlaylistLoadState.Loaded, int videos = 2, bool validId = true) =>
        new(new PlaylistEntry { Title = key, Url = "https://www.youtube.com/playlist?list=" + key }, key, validId)
        {
            State = state,
            VideoIds = Enumerable.Range(1, videos).Select(i => $"{key}-{i}").ToList()
        };

    private static string[] Keys(IEnumerable<PlaylistInfo> playlists) => playlists.Select(p => p.Key).ToArray();

    [Fact]
    public void TheCandidates_StartAfterTheSelectedPlaylist_AndWrapAround()
    {
        var playlists = new[] { Playlist("A"), Playlist("B"), Playlist("C"), Playlist("D") };

        Assert.Equal(new[] { "D", "A", "B" }, Keys(SwapPlanner.GetSwapCandidates(playlists, "C")));
        Assert.Equal(new[] { "B", "C", "D" }, Keys(SwapPlanner.GetSwapCandidates(playlists, "A")));
        Assert.Equal(new[] { "A", "B", "C" }, Keys(SwapPlanner.GetSwapCandidates(playlists, "D")));
    }

    [Fact]
    public void AfterAllPlaylists_TheCandidatesStartAtTheFirst()
    {
        var playlists = new[] { Playlist("A"), Playlist("B"), Playlist("C") };

        Assert.Equal(new[] { "A", "B", "C" }, Keys(SwapPlanner.GetSwapCandidates(playlists, null)));
    }

    [Fact]
    public void FailedAndEmptyPlaylists_AreSkipped_ThoseNotLoadedYetCount()
    {
        var playlists = new[]
        {
            Playlist("A"),
            Playlist("Failed", PlaylistLoadState.Failed),
            Playlist("Empty", videos: 0),
            Playlist("Invalid", PlaylistLoadState.NotLoaded, validId: false),
            Playlist("NotLoaded", PlaylistLoadState.NotLoaded, videos: 0),
            Playlist("Loading", PlaylistLoadState.Loading, videos: 0)
        };

        Assert.Equal(new[] { "NotLoaded", "Loading" }, Keys(SwapPlanner.GetSwapCandidates(playlists, "A")));
        Assert.Equal(new[] { "A", "NotLoaded", "Loading" }, Keys(SwapPlanner.GetSwapCandidates(playlists, null)));
    }

    [Fact]
    public void ASingleOrNoPlaylist_HasNoCandidate()
    {
        Assert.Empty(SwapPlanner.GetSwapCandidates(new[] { Playlist("A") }, "A"));
        Assert.Empty(SwapPlanner.GetSwapCandidates(Array.Empty<PlaylistInfo>(), null));
        Assert.Null(SwapPlanner.GetNextPlaylist(new[] { Playlist("A") }, "A", randomOrder: true, new Random(1)));
    }

    [Fact]
    public void TheNextPlaylist_IsTheFirstCandidate_OrARandomOneOfThem()
    {
        var playlists = new[] { Playlist("A"), Playlist("B"), Playlist("C"), Playlist("D") };

        Assert.Equal("C", SwapPlanner.GetNextPlaylist(playlists, "B", randomOrder: false, new Random(1))!.Key);

        // Random order: one Next(count) over the candidates (C, D, A after B), on the Random passed in.
        var expected = new Random(3);
        var random = new Random(3);
        for (var i = 0; i < 10; i++)
        {
            var candidates = new[] { "C", "D", "A" };
            Assert.Equal(
                candidates[expected.Next(candidates.Length)],
                SwapPlanner.GetNextPlaylist(playlists, "B", randomOrder: true, random)!.Key);
        }
    }
}

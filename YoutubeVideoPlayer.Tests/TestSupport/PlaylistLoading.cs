using YouTubeVideoPlayer.Playlists;

namespace YouTubeVideoPlayer.Tests.TestSupport;

/// <summary>Waiting for the playlists that load in the background.</summary>
public static class PlaylistLoading
{
    /// <summary>
    /// Waits until every playlist has loaded (or failed) and its videos are in the pool. The state alone is not enough: a
    /// playlist is marked as loaded a few callbacks before its videos join the pool, and a test that looks in between
    /// (it depends on the timing, so it happened only now and then) finds them missing.
    /// </summary>
    public static async Task WaitUntilLoadedAsync(this PlaylistManager manager)
    {
        await Async.WaitUntilAsync(() =>
            !manager.IsLoading
            && manager.Playlists.All(p => p.State != PlaylistLoadState.NotLoaded)
            && manager.Playlists
                .Where(p => manager.SelectedKey == null || p.Key == manager.SelectedKey)
                .SelectMany(p => p.VideoIds)
                .All(manager.IsInPool));

        // A playlist without new videos changes nothing in the pool, but its last callbacks (and events) are still queued
        // on this context: let them run too.
        for (var i = 0; i < 10; i++)
            await Task.Yield();
    }
}

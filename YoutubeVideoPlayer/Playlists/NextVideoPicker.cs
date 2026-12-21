using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace YouTubeVideoPlayer.Playlists
{
    /// <summary>
    /// Picks the video that plays next, and the videos a vote offers, from the pool of playable videos.
    /// </summary>
    /// <remarks>
    /// Pure logic without files or YouTube. Shuffled: a random video, never the current one. In order: the one after the
    /// current video, starting over after the last; without a current video of the pool, where the playlist left off
    /// (the resume index). The random numbers come from the <see cref="Random"/> passed in, so a seeded one gives the
    /// same picks every time.
    /// </remarks>
    internal sealed class NextVideoPicker
    {
        private readonly Random _random;

        public NextVideoPicker(Random random)
        {
            _random = random;
        }

        /// <summary>The video that plays after <paramref name="currentVideoId"/>; <c>false</c> if the pool is empty.</summary>
        /// <param name="resumeIndex">
        /// Where an ordered pool continues without a current video of its own; only asked for then.
        /// </param>
        public bool TryGetNextVideoId(
            IReadOnlyList<string> pool, bool shuffled, Func<int> resumeIndex, string? currentVideoId,
            [NotNullWhen(true)] out string? videoId)
        {
            if (pool.Count == 0)
            {
                videoId = null;
                return false;
            }

            var currentIndex = currentVideoId == null ? -1 : IndexOf(pool, currentVideoId);
            int index;
            if (!shuffled)
            {
                // The next one in playlist order; after the last video the playlist starts over. Without a current
                // video of this playlist (it was just selected again, or the app has just started) it continues where
                // it left off.
                index = currentIndex >= 0 ? (currentIndex + 1) % pool.Count : resumeIndex();
            }
            else if (currentIndex < 0 || pool.Count == 1)
            {
                index = _random.Next(pool.Count);
            }
            else
            {
                // A random video, but not the one that is just ending.
                index = _random.Next(pool.Count - 1);
                if (index >= currentIndex)
                    index++;
            }

            videoId = pool[index];
            return true;
        }

        /// <summary>
        /// Up to <paramref name="count"/> different videos that could play after <paramref name="currentVideoId"/>, never
        /// that one: random ones if shuffled, otherwise the ones that follow it in order.
        /// </summary>
        /// <param name="resumeIndex">
        /// Where an ordered pool continues without a current video of its own; only asked for then.
        /// </param>
        public IReadOnlyList<string> GetNextVideoIds(
            IReadOnlyList<string> pool, bool shuffled, Func<int> resumeIndex, int count, string? currentVideoId)
        {
            if (shuffled)
            {
                // Partial Fisher-Yates shuffle on a copy: only the first `count` positions are randomized.
                var copy = pool.Where(id => id != currentVideoId).ToArray();
                var take = Math.Min(count, copy.Length);
                for (var i = 0; i < take; i++)
                {
                    var j = _random.Next(i, copy.Length);
                    (copy[i], copy[j]) = (copy[j], copy[i]);
                }

                return copy.Take(take).ToList();
            }

            // The episodes that follow the current one (or, without a current video of this playlist, those from where it
            // left off); after the last one the playlist starts over, so the list is only shorter than `count` if the
            // playlist has fewer videos.
            var currentIndex = currentVideoId == null ? -1 : IndexOf(pool, currentVideoId);
            var first = currentIndex >= 0 ? currentIndex + 1 : resumeIndex();
            var next = new List<string>();
            for (var step = 0; step < pool.Count && next.Count < count; step++)
            {
                var id = pool[(first + step) % pool.Count];
                if (id != currentVideoId)
                    next.Add(id);
            }

            return next;
        }

        /// <summary>Position of a video in a list of video IDs, or -1 if it is not in it.</summary>
        internal static int IndexOf(IReadOnlyList<string> ids, string id)
        {
            for (var i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id)
                    return i;
            }

            return -1;
        }
    }
}

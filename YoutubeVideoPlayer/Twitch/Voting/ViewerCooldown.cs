using System;
using System.Collections.Generic;
using System.Linq;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>Which viewers have to wait before they may do something again (each on their own).</summary>
    public interface IViewerCooldown
    {
        /// <summary>How long the viewer still has to wait; zero if they do not.</summary>
        TimeSpan Remaining(ChatUser viewer);

        /// <summary>The viewer has to wait from now on.</summary>
        void Start(ChatUser viewer);
    }

    /// <summary>
    /// A cooldown of a fixed length per viewer (<see cref="ChatUser.Key"/>, so a renamed account keeps it). Kept in memory:
    /// a restart of the app clears it. A length of zero turns it off.
    /// </summary>
    public sealed class ViewerCooldown : IViewerCooldown
    {
        private readonly TimeSpan _length;
        private readonly TimeProvider _time;
        private readonly Dictionary<string, DateTimeOffset> _until = new(StringComparer.Ordinal);

        public ViewerCooldown(TimeSpan length, TimeProvider? timeProvider = null)
        {
            _length = length;
            _time = timeProvider ?? TimeProvider.System;
        }

        /// <summary>How many viewers are remembered (the ones whose cooldown is over are dropped on <see cref="Start"/>).</summary>
        internal int Count => _until.Count;

        public TimeSpan Remaining(ChatUser viewer)
        {
            if (!_until.TryGetValue(viewer.Key, out var until))
                return TimeSpan.Zero;

            var left = until - _time.GetUtcNow();
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }

        public void Start(ChatUser viewer)
        {
            var now = _time.GetUtcNow();
            foreach (var over in _until.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToList())
                _until.Remove(over);

            if (_length > TimeSpan.Zero)
                _until[viewer.Key] = now + _length;
        }
    }
}

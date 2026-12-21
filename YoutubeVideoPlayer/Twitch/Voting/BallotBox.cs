using System;
using System.Collections.Generic;
using System.Linq;

namespace YouTubeVideoPlayer.Twitch.Voting
{
    /// <summary>The ballots of one vote: one per viewer (<see cref="ChatUser.Key"/>); a later ballot replaces the earlier one.</summary>
    public sealed class BallotBox<TChoice>
    {
        private readonly Dictionary<string, TChoice> _ballots = new(StringComparer.Ordinal);

        /// <summary>The number of viewers who voted.</summary>
        public int Count => _ballots.Count;

        /// <summary>Every viewer's current choice.</summary>
        public IEnumerable<TChoice> Choices => _ballots.Values;

        /// <summary>Records <paramref name="choice"/> for the viewer; <c>false</c> if it is the one they had already made.</summary>
        public bool Cast(string voterKey, TChoice choice)
        {
            if (_ballots.TryGetValue(voterKey, out var earlier) && EqualityComparer<TChoice>.Default.Equals(earlier, choice))
                return false;

            _ballots[voterKey] = choice;
            return true;
        }

        /// <summary>How many viewers chose <paramref name="choice"/>.</summary>
        public int CountOf(TChoice choice) => _ballots.Values.Count(c => EqualityComparer<TChoice>.Default.Equals(c, choice));
    }
}

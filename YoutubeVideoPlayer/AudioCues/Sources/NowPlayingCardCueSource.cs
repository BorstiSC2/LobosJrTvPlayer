using System;
using YouTubeVideoPlayer.UI;

namespace YouTubeVideoPlayer.AudioCues.Sources
{
    /// <summary><see cref="CueEvent.NowPlayingCard"/>: from when the card starts to appear to when it starts to go away.</summary>
    public sealed class NowPlayingCardCueSource : ICueEventSource
    {
        private readonly INowPlayingCardEvents _card;
        private readonly TimeProvider _time;
        private object? _showing;

        public NowPlayingCardCueSource(INowPlayingCardEvents card, TimeProvider time)
        {
            _card = card;
            _time = time;
            _card.NowPlayingCardShowingChanged += OnShowingChanged;
        }

        public event EventHandler<CueOccurrence>? Occurred;

        private void OnShowingChanged(object? sender, bool showing)
        {
            if (showing == (_showing != null))
                return;

            var now = _time.GetUtcNow();
            if (showing)
            {
                _showing = new object();
                Occurred?.Invoke(this, new CueOccurrence(CueEvent.NowPlayingCard, CuePhase.Start, _showing, now));
            }
            else
            {
                var ended = _showing!;
                _showing = null;
                Occurred?.Invoke(this, new CueOccurrence(CueEvent.NowPlayingCard, CuePhase.End, ended, now));
            }
        }

        public void Dispose() => _card.NowPlayingCardShowingChanged -= OnShowingChanged;
    }
}

using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace YouTubeVideoPlayer.UI
{
    /// <summary>The keys the main window reacts to, as a table: a new shortcut is a new entry, not another case.</summary>
    public sealed class KeyboardShortcuts
    {
        private readonly Dictionary<Keys, Action> _actions = new();

        /// <summary>Runs <paramref name="action"/> for each of <paramref name="keys"/>; a later entry for a key replaces an earlier one.</summary>
        public KeyboardShortcuts On(Action action, params Keys[] keys)
        {
            foreach (var key in keys)
                _actions[key] = action;
            return this;
        }

        /// <summary>Runs the action of the key; <c>false</c> if the key has none.</summary>
        public bool Handle(Keys key)
        {
            if (!_actions.TryGetValue(key, out var action))
                return false;

            action();
            return true;
        }
    }
}

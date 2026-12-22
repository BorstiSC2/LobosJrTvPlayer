using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>Lets the user choose audio files (the seam in front of the Windows file dialog).</summary>
    public interface IFilePicker
    {
        /// <summary>The full paths of the chosen files; empty if the user cancelled.</summary>
        IReadOnlyList<string> PickAudioFiles(IWin32Window owner, bool multiple);
    }

    /// <summary>The Windows "Open" dialog.</summary>
    public sealed class FilePicker : IFilePicker
    {
        public IReadOnlyList<string> PickAudioFiles(IWin32Window owner, bool multiple)
        {
            var patterns = string.Join(";", AudioFileImporter.Extensions.Select(e => "*" + e));
            using var dialog = new OpenFileDialog
            {
                Title = multiple ? "Choose audio files" : "Choose an audio file",
                Filter = $"Audio files|{patterns}|All files|*.*",
                Multiselect = multiple,
                CheckFileExists = true
            };
            return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileNames : Array.Empty<string>();
        }
    }
}

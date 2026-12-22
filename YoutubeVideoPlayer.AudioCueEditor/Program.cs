using System;
using System.IO;
using System.Windows.Forms;
using YouTubeVideoPlayer.AudioCues;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>
    /// The editor for <c>audiocues.json</c>. It sits next to the player and edits the file there; another file can be given
    /// as argument (its folder is then the app folder, with its own <c>AudioCues</c> folder).
    /// </summary>
    internal static class Program
    {
        /// <summary>The editor's own log: the player clears and writes <c>errorlog.txt</c>.</summary>
        private const string LogFileName = "audiocueeditor-log.txt";

        [STAThread]
        private static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();

            var log = new FileLog(Path.Combine(AppContext.BaseDirectory, LogFileName));
            log.Clear();

            var paths = args.Length > 0
                ? new AudioCuePaths(Path.GetDirectoryName(Path.GetFullPath(args[0])), args[0])
                : new AudioCuePaths();
            var model = new CueEditorModel(new AudioCueFile(log, paths.ConfigFile), paths);
            model.Load();

            Application.Run(new CueEditorForm(log, model, new AudioFileImporter(paths), new FilePicker()));
        }
    }
}

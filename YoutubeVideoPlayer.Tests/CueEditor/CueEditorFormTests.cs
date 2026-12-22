using NSubstitute;
using NSubstitute.ExceptionExtensions;
using YouTubeVideoPlayer.AudioCues;
using YouTubeVideoPlayer.CueEditor;

namespace YouTubeVideoPlayer.Tests.CueEditor;

/// <summary>The editor's window, with the file dialog answered by a substitute.</summary>
public class CueEditorFormTests
{
    private sealed class Setup : IDisposable
    {
        private readonly TempDirectory _music = new();
        private readonly TempDirectory _app = new();

        public Setup(IAudioFileImporter? importer = null)
        {
            Paths = new AudioCuePaths(_app.Path);
            Store = new AudioCueFile(TestLog.Null, Paths.ConfigFile);
            Model = new CueEditorModel(Store, Paths);
            Model.Load();
            Form = new CueEditorForm(TestLog.Null, Model, importer ?? new AudioFileImporter(Paths), Picker).ShowHidden();
        }

        public AudioCuePaths Paths { get; }

        public AudioCueFile Store { get; }

        public CueEditorModel Model { get; }

        public IFilePicker Picker { get; } = Substitute.For<IFilePicker>();

        public CueEditorForm Form { get; }

        public ListView List => Get<ListView>("cues");

        public T Get<T>(string name) where T : Control => Form.All<T>().Single(c => c.Name == name);

        public string Music(string name)
        {
            File.WriteAllText(_music.File(name), name);
            return _music.File(name);
        }

        public void Pick(params string[] names) =>
            Picker.PickAudioFiles(Arg.Any<IWin32Window>(), Arg.Any<bool>()).Returns(names.Select(Music).ToList());

        public void AddCues(params string[] names)
        {
            Pick(names);
            Get<Button>("add").PerformClick();
        }

        public void Dispose()
        {
            Form.Dispose();
            _music.Dispose();
            _app.Dispose();
        }
    }

    private static void Run(Func<Setup, Task> test) => UiContext.Run(async () =>
    {
        using var setup = new Setup();
        await test(setup);
    }, sta: true);

    [Fact]
    public void Add_CopiesEachChosenFile_AndMakesACueOfIt() => Run(setup =>
    {
        setup.AddCues("horn.mp3", "bell.wav");

        Assert.True(File.Exists(setup.Paths.Resolve("AudioCues/horn.mp3")));
        Assert.Equal(new[] { "horn", "bell" }, setup.List.Items.Cast<ListViewItem>().Select(i => i.Text));
        Assert.True(setup.List.Items[1].Selected);
        Assert.Equal("AudioCues/bell.wav", setup.Get<TextBox>("file").Text);

        setup.Get<Button>("save").PerformClick();
        Assert.Equal(new[] { "AudioCues/horn.mp3", "AudioCues/bell.wav" }, setup.Store.Load().Settings!.Cues.Select(c => c.File));
        Assert.False(setup.Get<Button>("save").Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public void TheDetails_EditTheSelectedCue() => Run(setup =>
    {
        setup.AddCues("horn.mp3", "bell.wav");
        setup.List.Items[0].Selected = true;
        Assert.Equal("horn", setup.Get<TextBox>("name").Text);

        var anchor = setup.Get<ComboBox>("anchor");
        anchor.SelectedIndex = 1;
        setup.Get<TextBox>("offset").Text = "-5:00";
        Assert.Contains("5:00 before the end", setup.Get<Label>("timing").Text);
        Assert.Contains("5:00 before the end", setup.List.Items[0].SubItems[2].Text);

        setup.Get<CheckBox>("volume-default").Checked = false;
        setup.Get<NumericUpDown>("volume").Value = 40;
        setup.Get<Button>("save").PerformClick();

        var cues = setup.Store.Load().Settings!.Cues;
        Assert.Equal((CueAnchor.End, "-5:00", (int?)40), (cues[0].Anchor, cues[0].Offset, cues[0].Volume));
        Assert.Null(cues[0].FadeInMs);
        Assert.Null(cues[1].Volume);
        return Task.CompletedTask;
    });

    [Fact]
    public void TheEvent_DecidesWhatIsOffered() => Run(setup =>
    {
        setup.AddCues("horn.mp3");
        var events = setup.Get<ComboBox>("event");
        var anchor = setup.Get<ComboBox>("anchor");
        void Choose(CueEvent e) => events.SelectedIndex = CueEventCatalog.All.ToList().FindIndex(i => i.Event == e);

        Choose(CueEvent.SkipVote);
        Assert.Equal(3, anchor.Items.Count);
        Assert.False(setup.Get<ComboBox>("outcome").Visible);
        anchor.SelectedIndex = 1;
        Assert.True(setup.Get<ComboBox>("outcome").Visible);
        anchor.SelectedIndex = 2;
        Assert.True(setup.Get<NumericUpDown>("percent").Visible);
        Assert.False(setup.Get<TextBox>("offset").Visible);

        Choose(CueEvent.MainChannelLive);
        Assert.Single(anchor.Items);
        Assert.Equal(CueAnchor.Start, setup.Model.Selected!.Anchor);
        return Task.CompletedTask;
    });

    [Fact]
    public void ACueWithAProblem_IsNotSaved_AndTheMessageSaysWhy() => Run(setup =>
    {
        setup.AddCues("horn.mp3");
        setup.Get<TextBox>("offset").Text = "soon";
        Assert.StartsWith("\u26A0", setup.List.Items[0].Text);
        Assert.NotEmpty(setup.Get<Label>("problems").Text);

        string? message = null;
        Ui.AnswerNextMessageBox(DialogResult.OK, text => message = text);
        setup.Get<Button>("save").PerformClick();

        Assert.Contains("not a time", message);
        Assert.Empty(setup.Store.Load().Settings!.Cues);
        setup.Model.Load(); // nothing unsaved when the form closes
        return Task.CompletedTask;
    });

    [Fact]
    public void ChooseFile_AndDroppedFiles_ReplaceOrAdd() => Run(setup =>
    {
        setup.AddCues("horn.mp3");
        setup.Pick("bell.wav");
        setup.Get<Button>("chooseFile").PerformClick();
        Assert.Equal("AudioCues/bell.wav", setup.Model.Selected!.File);
        Assert.Equal("horn", setup.Model.Selected.Name);

        setup.Form.OnDrop(new[] { setup.Music("drop.ogg") }, ontoCue: true);
        Assert.Equal("AudioCues/drop.ogg", Assert.Single(setup.Model.Cues).File);
        setup.Form.OnDrop(new[] { setup.Music("more.ogg") }, ontoCue: false);
        Assert.Equal(2, setup.Model.Cues.Count);
        return Task.CompletedTask;
    });

    [Fact]
    public void AFailedCopy_IsShown_AndChangesNothing() => UiContext.Run(() =>
    {
        var importer = Substitute.For<IAudioFileImporter>();
        importer.Import(Arg.Any<string>()).Throws(new IOException("disk full"));
        using var setup = new Setup(importer);

        string? message = null;
        Ui.AnswerNextMessageBox(DialogResult.OK, text => message = text);
        setup.AddCues("horn.mp3");

        Assert.Contains("disk full", message);
        Assert.Empty(setup.Model.Cues);
        return Task.CompletedTask;
    }, sta: true);

    [Fact]
    public void TheCheckBox_SwitchesACueOff_AndDrawingTheListIsNoEdit() => Run(async setup =>
    {
        setup.AddCues("horn.mp3", "bell.wav");
        setup.Get<Button>("save").PerformClick();
        await Async.SettleAsync();
        Assert.False(setup.Model.IsDirty);

        setup.List.Items[0].Checked = false;
        await Async.WaitUntilAsync(() => setup.Model.IsDirty);
        Assert.Equal(new[] { false, true }, setup.Model.Cues.Select(c => c.Enabled));
        setup.Model.Save();
    });

    [Fact]
    public void TheDefaults_AreSaved() => Run(setup =>
    {
        setup.Get<TabControl>("tabs").SelectedIndex = 1;
        setup.Get<NumericUpDown>("default-backgroundVolume").Value = 15;
        setup.Get<CheckBox>("cuesEnabled").Checked = false;
        setup.Get<Button>("save").PerformClick();

        var settings = setup.Store.Load().Settings!;
        Assert.Equal(15, settings.Defaults.BackgroundVolumePercent);
        Assert.False(settings.Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public void ClosingWithChanges_AsksFirst() => Run(setup =>
    {
        setup.AddCues("horn.mp3");

        Ui.AnswerNextMessageBox(DialogResult.Cancel);
        setup.Form.Close();
        Assert.False(setup.Form.IsDisposed);

        Ui.AnswerNextMessageBox(DialogResult.Yes);
        setup.Form.Close();
        Assert.True(setup.Form.IsDisposed);
        Assert.Single(setup.Store.Load().Settings!.Cues);
        return Task.CompletedTask;
    });

    [Fact]
    public void AFileChangedElsewhere_IsReloaded_OrKeptIfTheUserWantsTheirChanges() => Run(setup =>
    {
        void ChangeElsewhere(int cues)
        {
            var settings = new AudioCueSettings();
            settings.Cues.AddRange(Enumerable.Range(0, cues).Select(i => new AudioCueEntry { Name = "elsewhere", File = "x.mp3" }));
            setup.Store.Save(settings);
        }

        ChangeElsewhere(1);
        setup.Form.CheckFileOnDisk();
        Assert.Equal("elsewhere", Assert.Single(setup.Model.Cues).Name);

        setup.Get<TextBox>("name").Text = "mine";
        ChangeElsewhere(2);
        Ui.AnswerNextMessageBox(DialogResult.No);
        setup.Form.CheckFileOnDisk();
        setup.Form.CheckFileOnDisk(); // not asked again
        Assert.Equal("mine", Assert.Single(setup.Model.Cues).Name);
        return Task.CompletedTask;
    });
}

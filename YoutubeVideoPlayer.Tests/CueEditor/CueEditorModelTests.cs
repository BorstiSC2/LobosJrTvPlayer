using YouTubeVideoPlayer.AudioCues;
using YouTubeVideoPlayer.CueEditor;

namespace YouTubeVideoPlayer.Tests.CueEditor;

/// <summary>The editor without its window.</summary>
public sealed class CueEditorModelTests : IDisposable
{
    private readonly TempDirectory _folder = new();
    private readonly AudioCuePaths _paths;
    private readonly AudioCueFile _file;
    private readonly CueEditorModel _model;

    public CueEditorModelTests()
    {
        _paths = new AudioCuePaths(_folder.Path);
        _file = new AudioCueFile(TestLog.Null, _paths.ConfigFile);
        _model = new CueEditorModel(_file, _paths);
        Directory.CreateDirectory(_paths.CueFolder);
        foreach (var name in new[] { "a", "b", "c" })
            File.WriteAllText(Path.Combine(_paths.CueFolder, name + ".mp3"), name);
    }

    public void Dispose() => _folder.Dispose();

    private string[] Names => _model.Cues.Select(c => c.Name).ToArray();

    private void AddThree()
    {
        _model.Load();
        foreach (var name in new[] { "a", "b", "c" })
            _model.Add($"AudioCues/{name}.mp3");
    }

    [Fact]
    public void AddedCues_AreNamedAfterTheirFile_Selected_AndSavedInOrder()
    {
        AddThree();
        Assert.Equal(new[] { "a", "b", "c" }, Names);
        Assert.Equal(2, _model.SelectedIndex);
        Assert.True(_model.IsDirty);

        _model.Move(-1);
        Assert.Equal(new[] { "a", "c", "b" }, Names);
        Assert.Equal(1, _model.SelectedIndex);
        _model.Save();

        Assert.False(_model.IsDirty);
        Assert.False(_model.HasChangedOnDisk());
        var saved = _file.Load().Settings!.Cues;
        Assert.Equal(new[] { ("a", 0), ("c", 1), ("b", 2) }, saved.Select(c => (c.Name, c.Order)));
        Assert.Equal(3, saved.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void MoveDuplicateAndRemove_KeepASensibleSelection()
    {
        AddThree();
        Assert.False(_model.CanMove(1));
        _model.Select(0);
        Assert.False(_model.CanMove(-1));

        _model.Duplicate();
        Assert.Equal(new[] { "a", "a (copy)", "b", "c" }, Names);
        Assert.Equal(1, _model.SelectedIndex);
        Assert.NotEqual(_model.Cues[0].Id, _model.Cues[1].Id);

        _model.Select(3);
        _model.Remove();
        Assert.Equal(2, _model.SelectedIndex);
        while (_model.Selected != null)
            _model.Remove();
        Assert.Empty(_model.Cues);
        Assert.Equal(-1, _model.SelectedIndex);
    }

    [Fact]
    public void ChangingTheEvent_DropsWhatItDoesNotHave()
    {
        AddThree();
        _model.Edit(c => c.Event = CueEvent.SkipVote);
        _model.Edit(c => { c.Anchor = CueAnchor.End; c.Outcome = CueOutcome.Passed; });
        _model.Edit(c => c.Event = CueEvent.Video);
        Assert.Equal(CueOutcome.Any, _model.Selected!.Outcome);

        _model.Edit(c => c.Anchor = CueAnchor.Percent);
        Assert.Equal(50, _model.Selected.Percent);
        _model.Edit(c => c.Event = CueEvent.MainChannelLive);
        Assert.Equal(CueAnchor.Start, _model.Selected.Anchor);
        Assert.Null(_model.Selected.Percent);
        Assert.Empty(_model.Problems(_model.SelectedIndex));
    }

    [Fact]
    public void ACueWithAProblem_BlocksSaving_UnlessItIsOff()
    {
        AddThree();
        _model.Edit(c => c.Offset = "soon");
        Assert.Equal(new[] { 2 }, _model.BlockingCues());
        Assert.Throws<InvalidOperationException>(() => _model.Save());

        _model.SetCueEnabled(2, false);
        Assert.True(_model.CanSave);
        _model.Save();
    }

    [Fact]
    public void AFileThatCannotBeRead_IsNeverWritten()
    {
        File.WriteAllText(_paths.ConfigFile, "{ broken");
        _model.Load();
        Assert.NotNull(_model.ReadOnlyReason);
        Assert.False(_model.CanSave);

        File.WriteAllText(_paths.ConfigFile, """{ "version": 99 }""");
        Assert.True(_model.HasChangedOnDisk());
        _model.Load();
        Assert.NotNull(_model.ReadOnlyReason);
    }

    [Fact]
    public void Load_SortsByOrder_AndRepairsMissingAndDoubleIds()
    {
        var settings = new AudioCueSettings();
        settings.Cues.Add(new AudioCueEntry { Id = "x", Name = "last", Order = 9 });
        settings.Cues.Add(new AudioCueEntry { Id = "x", Name = "first", Order = 1 });
        settings.Cues.Add(new AudioCueEntry { Name = "second", Order = 1 });
        _file.Save(settings);

        _model.Load();

        Assert.Equal(new[] { "first", "second", "last" }, Names);
        Assert.Equal(3, _model.Cues.Select(c => c.Id).Distinct().Count());
        Assert.False(_model.IsDirty);
    }
}

/// <summary>Chosen audio files are copied into the app's folder.</summary>
public sealed class AudioFileImporterTests : IDisposable
{
    private readonly TempDirectory _app = new();
    private readonly TempDirectory _music = new();
    private readonly AudioCuePaths _paths;
    private readonly AudioFileImporter _importer;

    public AudioFileImporterTests()
    {
        _paths = new AudioCuePaths(_app.Path);
        _importer = new AudioFileImporter(_paths);
    }

    public void Dispose()
    {
        _app.Dispose();
        _music.Dispose();
    }

    private string Source(string name, string content)
    {
        File.WriteAllText(_music.File(name), content);
        return _music.File(name);
    }

    private string[] Copies => Directory.GetFiles(_paths.CueFolder).Select(f => Path.GetFileName(f)!).Order().ToArray();

    [Fact]
    public void AFile_IsCopied_AndTheOriginalStays()
    {
        var source = Source("horn.mp3", "horn");

        Assert.Equal("AudioCues/horn.mp3", _importer.Import(source));

        Assert.Equal("horn", File.ReadAllText(_paths.Resolve("AudioCues/horn.mp3")));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void TheSameFileAgain_IsReused_AnotherOneWithItsNameGetsANumber()
    {
        _importer.Import(Source("horn.mp3", "horn"));
        Assert.Equal("AudioCues/horn.mp3", _importer.Import(Source("horn.mp3", "horn")));
        Assert.Equal("AudioCues/horn (2).mp3", _importer.Import(Source("horn.mp3", "HORN")));
        Assert.Equal("AudioCues/horn (2).mp3", _importer.Import(Source("horn.mp3", "HORN")));

        Assert.Equal(new[] { "horn (2).mp3", "horn.mp3" }, Copies);
        Assert.Equal("horn", File.ReadAllText(_paths.Resolve("AudioCues/horn.mp3"))); // never overwritten
    }

    [Fact]
    public void AFileInTheFolder_IsUsedWhereItIs()
    {
        var stored = _importer.Import(Source("horn.mp3", "horn"));
        Assert.Equal(stored, _importer.Import(_paths.Resolve(stored)));
        Assert.Single(Copies);
    }

    [Theory]
    [InlineData("a.MP3", true)]
    [InlineData("a.wav", true)]
    [InlineData("a.txt", false)]
    [InlineData("a", false)]
    public void OnlyAudioFiles_AreAccepted(string name, bool audio) => Assert.Equal(audio, AudioFileImporter.IsAudioFile(name));
}

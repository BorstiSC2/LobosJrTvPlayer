using LibVLCSharp.Shared;
using YouTubeVideoPlayer.AudioCues;

namespace YouTubeVideoPlayer.Tests.AudioCues;

/// <summary>Real LibVLC and a real sound file, played without sound.</summary>
public class VlcClipPlayerTests
{
    static VlcClipPlayerTests() => Core.Initialize();

    private static string WriteWav(TempDirectory folder, TimeSpan length, int loudness = 1000)
    {
        const int rate = 8000;
        var samples = (int)(length.TotalSeconds * rate);
        var path = folder.File("clip.wav");
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + samples * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (var i = 0; i < samples; i++)
            writer.Write((short)(loudness * Math.Sin(i * 0.3)));
        return path;
    }

    [Fact]
    public async Task AClip_ReportsItsLengthAndTime_AndEnds()
    {
        using var folder = new TempDirectory();
        using var vlc = new LibVLC("--aout=dummy");
        using var player = new VlcClipPlayer(TestLog.Null, vlc, audioOutput: null);

        var clip = player.Play(WriteWav(folder, TimeSpan.FromSeconds(1)), 0.5);

        await Async.WaitUntilAsync(() => clip.Length != null, because: "the length");
        Assert.InRange(clip.Length!.Value.TotalSeconds, 0.9, 1.1);
        clip.Volume = 1;
        await Async.WaitUntilAsync(() => clip.IsFinished, because: "the end");
        clip.Stop();
        clip.Stop();
        Assert.Null(clip.Length); // a stopped clip is not asked any more
    }

    /// <summary>
    /// The real output of the clips, with a silent file: a clip shorter than VLC's usual read-ahead for files (1 s) was
    /// "over" after 0.1 s, and its sound cut off.
    /// </summary>
    [SoundDeviceTheory]
    [InlineData(0.3)]
    [InlineData(0.8)]
    public async Task AShortClip_PlaysToItsEnd_OnTheOutputOfTheClips(double seconds)
    {
        using var folder = new TempDirectory();
        using var vlc = new LibVLC();
        using var player = new VlcClipPlayer(TestLog.Null, vlc);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var clip = player.Play(WriteWav(folder, TimeSpan.FromSeconds(seconds), loudness: 0), 1);

        await Async.WaitUntilAsync(() => clip.IsFinished, because: "the end");
        Assert.InRange(watch.Elapsed.TotalSeconds, seconds * 0.9, seconds + 5);
    }

    [Fact]
    public async Task AFileThatIsNoSound_IsFinishedAtOnce()
    {
        using var folder = new TempDirectory();
        using var vlc = new LibVLC("--aout=dummy");
        using var player = new VlcClipPlayer(TestLog.Null, vlc, audioOutput: null);

        var clip = player.Play(folder.File("missing.mp3"), 1);

        await Async.WaitUntilAsync(() => clip.IsFinished);
    }

    [Fact]
    public async Task Dispose_StopsWhatPlays_BeforeLibVlcGoes()
    {
        using var folder = new TempDirectory();
        var log = new RecordingLog();
        using var vlc = new LibVLC("--aout=dummy");
        var player = new VlcClipPlayer(log, vlc, audioOutput: null);
        var clip = player.Play(WriteWav(folder, TimeSpan.FromSeconds(20)), 1);
        await Async.WaitUntilAsync(() => clip.Length != null);

        player.Dispose();

        Assert.True(clip.IsFinished);
        Assert.Empty(log.Entries);
        Assert.Throws<ObjectDisposedException>(() => player.Play("x", 1));
    }
}

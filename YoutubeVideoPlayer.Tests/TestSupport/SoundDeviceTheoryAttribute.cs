using System.Runtime.InteropServices;

namespace YouTubeVideoPlayer.Tests.TestSupport;

/// <summary>
/// A test that plays on the real Windows sound output (a silent file). Skipped on a computer without a sound device,
/// such as a build server, where VLC cannot open the output.
/// </summary>
public sealed class SoundDeviceTheoryAttribute : TheoryAttribute
{
    public SoundDeviceTheoryAttribute()
    {
        if (waveOutGetNumDevs() == 0)
            Skip = "This computer has no sound device.";
    }

    [DllImport("winmm.dll")]
    private static extern uint waveOutGetNumDevs();
}

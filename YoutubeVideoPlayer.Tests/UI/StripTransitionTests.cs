using System.Drawing;
using Microsoft.Extensions.Time.Testing;
using YouTubeVideoPlayer.UI;

namespace YouTubeVideoPlayer.Tests.UI;

public class StripTransitionTests
{
    private static readonly Size Nothing = new(0, 64);
    private static readonly Size Narrow = new(200, 64);
    private static readonly Size Wide = new(400, 64);

    /// <summary>A transition and the pill it sizes, as the strip applies it.</summary>
    private sealed class Strip
    {
        public Strip()
        {
            Transition = new StripTransition(Time);
            Transition.Restart();
        }

        public FakeTimeProvider Time { get; } = new();

        public StripTransition Transition { get; }

        public Size Size { get; private set; } = Nothing;

        /// <summary>Lets <paramref name="milliseconds"/> pass, moves the transition once and applies its size.</summary>
        public StripStep Step(double milliseconds, string? desired, Size target)
        {
            Time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            var step = Transition.Advance(desired, Size, target);
            if (step.Size is { } size)
                Size = size;
            return step;
        }

        /// <summary>Runs in frames of 10 ms until nothing moves any more.</summary>
        public void Finish(string? desired, Size target)
        {
            for (var i = 0; i < 100 && Transition.IsAnimating(desired, Size, target); i++)
                Step(10, desired, target);

            Assert.False(Transition.IsAnimating(desired, Size, target));
        }

        public bool IsAnimating(string? desired, Size target) => Transition.IsAnimating(desired, Size, target);
    }

    /// <summary>A strip that shows "a" at <paramref name="size"/>, fully visible.</summary>
    private static Strip Showing(Size size)
    {
        var strip = new Strip();
        strip.Finish("a", size);
        Assert.Equal(size, strip.Size);
        return strip;
    }

    [Fact]
    public void NothingShown_IsStill()
    {
        var strip = new Strip();
        Assert.Null(strip.Transition.ShownKey);
        Assert.False(strip.IsAnimating(null, Nothing));
        Assert.Equal(StripChange.None, strip.Step(100, null, Nothing).Change);
        Assert.Equal(0, strip.Transition.BoxAlpha);
    }

    [Fact]
    public void Appearing_TakesItsSizeAtOnce_AndFadesInTogetherWithThePill()
    {
        var strip = new Strip();
        Assert.True(strip.IsAnimating("a", Narrow));

        var step = strip.Step(10, "a", Narrow);
        Assert.Equal(StripChange.Swapped, step.Change);
        Assert.Equal(Narrow, step.Size); // no growing from nothing
        Assert.Equal("a", strip.Transition.ShownKey);

        strip.Step(75, "a", Narrow);
        Assert.Equal(0.5, strip.Transition.BoxAlpha, 6);
        Assert.Equal(strip.Transition.BoxAlpha, strip.Transition.ContentAlpha, 6);

        strip.Step(80, "a", Narrow);
        Assert.Equal(1, strip.Transition.BoxAlpha);
        Assert.Equal(1, strip.Transition.ContentAlpha);
        Assert.False(strip.IsAnimating("a", Narrow));
    }

    [Fact]
    public void Switching_FadesOutTheText_ThenResizesWithEaseInOut_ThenFadesInTheNewText()
    {
        var strip = Showing(Narrow);

        // The old text fades out; the pill stays.
        Assert.Equal(StripChange.None, strip.Step(75, "b", Wide).Change);
        Assert.Equal(0.5, strip.Transition.ContentAlpha, 6);
        Assert.Equal(1, strip.Transition.BoxAlpha);
        Assert.Equal(Narrow, strip.Size);

        // At zero the new content takes its place, still at the old size.
        var swap = strip.Step(75, "b", Wide);
        Assert.Equal(StripChange.Swapped, swap.Change);
        Assert.Null(swap.Size);
        Assert.Equal("b", strip.Transition.ShownKey);

        // The resize starts with the next frame and eases in and out over its duration.
        strip.Step(10, "b", Wide);
        Assert.True(strip.Transition.IsResizing);
        Assert.Equal(Narrow, strip.Size);

        strip.Step(50, "b", Wide); // a quarter: eased to an eighth
        Assert.Equal(225, strip.Size.Width);
        strip.Step(50, "b", Wide); // half way
        Assert.Equal(300, strip.Size.Width);
        strip.Step(50, "b", Wide); // three quarters: eased to seven eighths
        Assert.Equal(375, strip.Size.Width);
        Assert.Equal(0, strip.Transition.ContentAlpha); // the text waits for the pill

        strip.Step(50, "b", Wide);
        Assert.Equal(Wide, strip.Size);
        Assert.False(strip.Transition.IsResizing);

        // Then the new text fades in; the pill stays as it is.
        strip.Step(75, "b", Wide);
        Assert.Equal(0.5, strip.Transition.ContentAlpha, 6);
        Assert.Equal(1, strip.Transition.BoxAlpha);

        strip.Finish("b", Wide);
        Assert.Equal(1, strip.Transition.ContentAlpha);
    }

    [Fact]
    public void ASwitchThatTurnsAround_FadesBackInFromWhereItIs()
    {
        var strip = Showing(Narrow);
        strip.Step(75, "b", Wide);
        Assert.Equal(0.5, strip.Transition.ContentAlpha, 6);

        // "a" is wanted again before "b" took its place: no swap, the text fades back in from half.
        var step = strip.Step(30, "a", Narrow);
        Assert.Equal(StripChange.None, step.Change);
        Assert.Equal(0.7, strip.Transition.ContentAlpha, 6);
        Assert.Equal("a", strip.Transition.ShownKey);
        Assert.Equal(Narrow, strip.Size);
    }

    [Fact]
    public void AnInterruptedResize_ContinuesFromTheCurrentSize()
    {
        var strip = Showing(Narrow);
        strip.Step(10, "a", Wide); // the resize starts
        strip.Step(100, "a", Wide);
        Assert.Equal(300, strip.Size.Width);

        // Back to the narrow width: a new resize from 300, not a jump.
        strip.Step(10, "a", Narrow);
        Assert.Equal(300, strip.Size.Width);
        strip.Step(100, "a", Narrow);
        Assert.Equal(250, strip.Size.Width);
        strip.Step(100, "a", Narrow);
        Assert.Equal(Narrow, strip.Size);
        Assert.False(strip.IsAnimating("a", Narrow));
    }

    [Fact]
    public void ASwitchDuringTheFadeIn_FadesOutFromTheCurrentAlpha()
    {
        var strip = Showing(Narrow);
        Assert.Equal(StripChange.Swapped, strip.Step(150, "b", Narrow).Change);
        strip.Step(90, "b", Narrow);
        Assert.Equal(0.6, strip.Transition.ContentAlpha, 6);

        strip.Step(30, "c", Narrow);
        Assert.Equal(0.4, strip.Transition.ContentAlpha, 6);
        Assert.Equal(1, strip.Transition.BoxAlpha);
    }

    [Fact]
    public void Hiding_FadesThePillAndTheTextTogether_InPlace_ThenHasNoWidth()
    {
        var strip = Showing(Narrow);

        Assert.Equal(StripChange.None, strip.Step(75, null, Nothing).Change);
        Assert.Equal(0.5, strip.Transition.BoxAlpha, 6);
        Assert.Equal(0.5, strip.Transition.ContentAlpha, 6);
        Assert.Equal(Narrow, strip.Size); // no shrinking

        var step = strip.Step(75, null, Nothing);
        Assert.Equal(StripChange.Hidden, step.Change);
        Assert.Equal(Nothing, step.Size);
        Assert.Null(strip.Transition.ShownKey);
        Assert.Equal(0, strip.Transition.BoxAlpha);
        Assert.Equal(0, strip.Transition.ContentAlpha);
        Assert.False(strip.IsAnimating(null, Nothing));
    }

    [Fact]
    public void HidingHalfwayThroughACrossFade_BothReachZeroAtTheSameMoment()
    {
        var strip = Showing(Narrow);
        strip.Step(75, "b", Wide);
        Assert.Equal(0.5, strip.Transition.ContentAlpha, 6);
        Assert.Equal(1, strip.Transition.BoxAlpha);

        // The text keeps its share of the pill's alpha, so both are gone together.
        strip.Step(75, null, Nothing);
        Assert.Equal(0.5, strip.Transition.BoxAlpha, 6);
        Assert.Equal(0.25, strip.Transition.ContentAlpha, 6);

        Assert.Equal(StripChange.Hidden, strip.Step(75, null, Nothing).Change);
    }

    [Fact]
    public void ShowingAgainWhileItFadesOut_TakesTheNewContentWithoutAResize()
    {
        var strip = Showing(Narrow);
        strip.Step(75, null, Nothing);

        // The text is not gone yet: it fades out further, and the new one takes the old one's place in the pill.
        Assert.Equal(StripChange.Swapped, strip.Step(75, "b", Wide).Change);
        Assert.Equal(Narrow, strip.Size);
        Assert.Equal(0.5, strip.Transition.BoxAlpha, 6);
    }

    [Fact]
    public void Restart_DoesNotMakeUpTheTimeItStoodStill()
    {
        var strip = Showing(Narrow);
        strip.Time.Advance(TimeSpan.FromMinutes(5));
        strip.Transition.Restart();

        strip.Step(30, "b", Narrow);
        Assert.Equal(0.8, strip.Transition.ContentAlpha, 6);
    }
}

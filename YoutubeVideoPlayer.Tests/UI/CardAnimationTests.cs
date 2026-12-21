using Microsoft.Extensions.Time.Testing;
using YouTubeVideoPlayer.UI;

namespace YouTubeVideoPlayer.Tests.UI;

public class CardAnimationTests
{
    private readonly FakeTimeProvider _time = new();

    private CardAnimation Opening()
    {
        var animation = new CardAnimation(_time) { Open = true };
        animation.Restart();
        return animation;
    }

    /// <summary>Lets <paramref name="milliseconds"/> pass and moves the animation once.</summary>
    private void Step(CardAnimation animation, double milliseconds)
    {
        _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
        animation.Advance();
    }

    /// <summary>Moves the animation in frames of 5 ms.</summary>
    private void Run(CardAnimation animation, double milliseconds)
    {
        for (var t = 0.0; t < milliseconds; t += 5)
            Step(animation, 5);
    }

    private CardAnimation Opened()
    {
        var animation = Opening();
        Step(animation, 1000);
        return animation;
    }

    [Fact]
    public void ClosedAtFirst_AndStill()
    {
        var animation = new CardAnimation(_time);
        Step(animation, 100);

        Assert.Equal(0, animation.Progress);
        Assert.Equal(1, animation.Opacity);
        Assert.True(animation.IsClosed);
        Assert.False(animation.IsAnimating);
    }

    [Fact]
    public void Opening_FirstPopsTheCircle_ThenGrowsThePill_ThenFadesInTheText()
    {
        var animation = Opening();
        Assert.True(animation.IsAnimating);

        // 10 % open: the circle pops up, nothing else yet.
        Step(animation, 55);
        Assert.Equal(0.1, animation.Progress, 6);
        Assert.InRange(animation.CircleScale, 0.4, 1);
        Assert.InRange(animation.CircleAlpha, 0.5, 0.9);
        Assert.Equal(0, animation.Grow);
        Assert.Equal(0, animation.TextAlpha);

        // Half open: the circle is there, the pill grows, the text is not there yet.
        Step(animation, 220);
        Assert.Equal(0.5, animation.Progress, 6);
        Assert.Equal(1, animation.CircleAlpha);
        Assert.InRange(animation.Grow, 0.1, 0.9);
        Assert.Equal(0, animation.TextAlpha);
        Assert.Equal(1, animation.TextRise);

        // 85 % open: the pill is full, the text fades in, rising.
        Step(animation, 192.5);
        Assert.Equal(0.85, animation.Progress, 6);
        Assert.Equal(1, animation.Grow);
        Assert.Equal(0.5, animation.TextAlpha, 6);
        Assert.InRange(animation.TextRise, 0.01, 0.99);

        Step(animation, 82.5);
        Assert.Equal(1, animation.Progress, 6);
        Assert.Equal(1, animation.CircleScale, 6);
        Assert.Equal(1, animation.TextAlpha, 6);
        Assert.Equal(0, animation.TextRise, 6);

        Run(animation, 100);
        Assert.Equal(1, animation.Progress);
        Assert.False(animation.IsAnimating);
    }

    [Fact]
    public void TheCircle_OvershootsAndSettles()
    {
        var animation = Opening();
        var largest = 0.0;
        for (var i = 0; i < 40; i++)
        {
            Step(animation, 5);
            largest = Math.Max(largest, animation.CircleScale);
        }

        Assert.True(largest > 1.03, $"largest scale {largest}");
        Run(animation, 1000);
        Assert.Equal(1, animation.CircleScale, 6);
    }

    [Fact]
    public void Closing_FadesOutAsItIs_ThenStartsOverFromTheCircle()
    {
        var animation = Opened();
        animation.Open = false;
        Assert.True(animation.IsAnimating);

        Step(animation, CardAnimation.CloseDuration.TotalMilliseconds / 2);
        Assert.Equal(1, animation.Progress); // it does not close up, it fades
        Assert.Equal(0.5, animation.Opacity, 6);
        Assert.Equal(0.5, animation.CircleAlpha, 6);
        Assert.Equal(0.5, animation.TextAlpha, 6);
        Assert.Equal(1, animation.Grow);
        Assert.False(animation.IsClosed);

        Step(animation, CardAnimation.CloseDuration.TotalMilliseconds / 2);
        Assert.Equal(0, animation.Progress);
        Assert.Equal(1, animation.Opacity); // ready for the next opening
        Assert.True(animation.IsClosed);
        Assert.False(animation.IsAnimating);
    }

    [Fact]
    public void ShownAgainWhileItFades_FadesBackIn_WithoutClosingUp()
    {
        var animation = Opened();
        animation.Open = false;
        Step(animation, 100);
        Assert.Equal(0.6, animation.Opacity, 6);

        animation.Open = true;
        Step(animation, 50);
        Assert.Equal(0.8, animation.Opacity, 6);
        Assert.Equal(1, animation.Progress);

        Step(animation, 60);
        Assert.Equal(1, animation.Opacity);
        Assert.False(animation.IsAnimating);
    }

    [Fact]
    public void AnOpeningThatTurnsAround_FadesOutWhereItIs_AndOpensOnFromThereIfShownAgain()
    {
        var animation = Opening();
        Step(animation, 165); // 30 % open
        animation.Open = false;

        Step(animation, 125);
        Assert.Equal(0.3, animation.Progress, 6);
        Assert.Equal(0.5, animation.Opacity, 6);

        animation.Open = true;
        Step(animation, 55);
        Assert.Equal(0.4, animation.Progress, 6);
        Assert.Equal(0.72, animation.Opacity, 6);
    }

    [Fact]
    public void Restart_DoesNotMakeUpTheTimeItStoodStill()
    {
        var animation = new CardAnimation(_time);
        _time.Advance(TimeSpan.FromMinutes(5));

        animation.Open = true;
        animation.Restart();
        Step(animation, 55);
        Assert.Equal(0.1, animation.Progress, 6);
    }
}

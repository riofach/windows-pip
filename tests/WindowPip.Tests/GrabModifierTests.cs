using WindowPip.Config;
using WindowPip.Interaction;
using Xunit;

namespace WindowPip.Tests;

public class GrabModifierTests
{
    [Theory]
    [InlineData("Alt", "Alt")]
    [InlineData("alt", "Alt")]
    [InlineData("  ALT  ", "Alt")]
    [InlineData("Ctrl", "Ctrl")]
    [InlineData("control", "Ctrl")]
    [InlineData("Shift", "Shift")]
    [InlineData("Windows", "Win")]
    public void RecognisedNames_Parse(string spec, string expected)
    {
        Assert.True(GrabModifier.TryParse(spec, out var parsed));
        Assert.Equal(expected, parsed.Text);
        Assert.NotEqual(0, parsed.Primary);
    }

    [Fact]
    public void Win_CarriesBothKeys()
    {
        // The only modifier with no single virtual key covering both sides, so the
        // right-hand Windows key would silently fail to grab without this.
        Assert.True(GrabModifier.TryParse("Win", out var win));

        Assert.NotEqual(0, win.Secondary);
        Assert.NotEqual(win.Primary, win.Secondary);
    }

    [Theory]
    [InlineData("Shift")]
    [InlineData("Ctrl")]
    [InlineData("Alt")]
    public void SingleKeyModifiers_HaveNoSecondary(string spec)
    {
        Assert.True(GrabModifier.TryParse(spec, out var parsed));

        Assert.Equal(0, parsed.Secondary);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Meta")]
    [InlineData("Ctrl+Alt")]
    [InlineData("F1")]
    public void UnrecognisedSpecs_AreRejected(string? spec)
    {
        Assert.False(GrabModifier.TryParse(spec, out _));
    }

    [Fact]
    public void UnrecognisedSpec_FallsBackToTheDefault_RatherThanDisablingTheGrab()
    {
        // A typo in the config file must not leave a frame that cannot be moved, with
        // nothing on screen to say why.
        var parsed = GrabModifier.ParseOrDefault("Hyper", AppConfig.DefaultGrabModifier);

        Assert.Equal(AppConfig.DefaultGrabModifier, parsed.Text);
        Assert.NotEqual(0, parsed.Primary);
    }
}

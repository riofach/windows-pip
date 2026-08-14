using WindowPip.Mirror;
using Xunit;

namespace WindowPip.Tests;

public class FrameGeometryTests
{
    private const double MinWidth = 96;

    [Fact]
    public void LandscapeSource_TallRequest_ReturnsSourceRatio()
    {
        var source = new SizeD(1920, 1080);

        var fitted = FrameGeometry.Fit(source, requested: new SizeD(400, 900), MinWidth);

        Assert.Equal(400, fitted.Width, 3);
        Assert.Equal(225, fitted.Height, 3);
    }

    [Fact]
    public void PortraitSource_ProducesPortraitFrame()
    {
        // The ratio comes from the source, not from an assumption about video.
        var source = new SizeD(1080, 1920);

        var fitted = FrameGeometry.Fit(source, requested: new SizeD(300, 300), MinWidth);

        Assert.Equal(300, fitted.Width, 3);
        Assert.Equal(533.333, fitted.Height, 3);
        Assert.True(fitted.Height > fitted.Width);
    }

    [Fact]
    public void RequestBelowFloor_ReturnsFloor_NeverZeroOrNegative()
    {
        var source = new SizeD(1600, 900);

        var fitted = FrameGeometry.Fit(source, requested: new SizeD(-50, 10), MinWidth);

        Assert.Equal(MinWidth, fitted.Width, 3);
        Assert.True(fitted.Height > 0);
    }

    [Fact]
    public void RequestLargerThanSource_IsAllowed_AndKeepsRatio()
    {
        var source = new SizeD(640, 480);

        var fitted = FrameGeometry.Fit(source, requested: new SizeD(1280, 0), MinWidth);

        Assert.Equal(1280, fitted.Width, 3);
        Assert.Equal(960, fitted.Height, 3);
    }

    [Fact]
    public void ReshapeForSource_KeepsPositionAndWidth_ChangesHeight()
    {
        // AE6: attaching a differently-shaped source keeps position and width.
        var current = new RectD(X: 1500, Y: 800, Width: 320, Height: 180);

        var reshaped = FrameGeometry.ReshapeForSource(current, new SizeD(1080, 1920), MinWidth);

        Assert.Equal(1500, reshaped.X, 3);
        Assert.Equal(800, reshaped.Y, 3);
        Assert.Equal(320, reshaped.Width, 3);
        Assert.Equal(568.889, reshaped.Height, 3);
    }

    [Fact]
    public void ClampIntoBounds_PullsBackAFullyOffscreenFrame()
    {
        var screen = new RectD(0, 0, 1920, 1080);
        var stranded = new RectD(X: 4000, Y: 3000, Width: 320, Height: 180);

        var clamped = FrameGeometry.ClampIntoBounds(stranded, screen);

        Assert.True(clamped.X < screen.Right);
        Assert.True(clamped.Y < screen.Bottom);
        Assert.True(clamped.Right > screen.X);
        Assert.True(clamped.Bottom > screen.Y);
    }

    [Fact]
    public void ClampIntoBounds_LeavesAFullyVisibleFrameAlone()
    {
        var screen = new RectD(0, 0, 1920, 1080);
        var frame = new RectD(X: 1560, Y: 860, Width: 320, Height: 180);

        Assert.Equal(frame, FrameGeometry.ClampIntoBounds(frame, screen));
    }

    [Fact]
    public void ClampIntoBounds_HandlesNegativeOriginMonitor()
    {
        // A second monitor placed to the left of the primary has negative coordinates.
        var screen = new RectD(-1920, 0, 1920, 1080);
        var frame = new RectD(X: -5000, Y: 500, Width: 320, Height: 180);

        var clamped = FrameGeometry.ClampIntoBounds(frame, screen);

        Assert.True(clamped.Right > screen.X);
    }

    [Fact]
    public void Rescale_KeepsPhysicalSizeAcrossScaleFactors()
    {
        // 320 logical units at 100% must become 480 at 150% to look the same size.
        var frame = new RectD(0, 0, 320, 180);

        var rescaled = FrameGeometry.Rescale(frame, fromScale: 1.0, toScale: 1.5);

        Assert.Equal(480, rescaled.Width, 3);
        Assert.Equal(270, rescaled.Height, 3);
    }

    [Fact]
    public void Rescale_IsIdentityWhenScaleIsUnchanged()
    {
        var frame = new RectD(10, 20, 320, 180);

        Assert.Equal(frame, FrameGeometry.Rescale(frame, 1.25, 1.25));
    }
}

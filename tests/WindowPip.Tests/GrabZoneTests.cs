using WindowPip.Interaction;
using WindowPip.Mirror;
using Xunit;

namespace WindowPip.Tests;

public class GrabZoneTests
{
    private static readonly RectD Frame = new(X: 1000, Y: 800, Width: 320, Height: 180);
    private static readonly SizeD Source = new(1920, 1080);

    private const double MinWidth = 96;

    [Fact]
    public void Centre_Moves()
    {
        Assert.Equal(GrabAction.Move, GrabZone.Classify(Frame, new PointD(1160, 890)));
    }

    [Theory]
    [InlineData(1002, 890, GrabAction.ResizeLeft)]
    [InlineData(1318, 890, GrabAction.ResizeRight)]
    [InlineData(1160, 802, GrabAction.ResizeTop)]
    [InlineData(1160, 978, GrabAction.ResizeBottom)]
    [InlineData(1002, 802, GrabAction.ResizeTopLeft)]
    [InlineData(1318, 802, GrabAction.ResizeTopRight)]
    [InlineData(1002, 978, GrabAction.ResizeBottomLeft)]
    [InlineData(1318, 978, GrabAction.ResizeBottomRight)]
    public void EdgesAndCorners_AreClassified(double x, double y, GrabAction expected)
    {
        Assert.Equal(expected, GrabZone.Classify(Frame, new PointD(x, y)));
    }

    [Fact]
    public void SmallFrame_StillHasAMoveRegion()
    {
        // The cap exists for exactly this: at 96x54 two untrimmed 10px edges would
        // leave a 76x34 middle, and by 60px wide they would meet (R6, AE3).
        var tiny = new RectD(X: 0, Y: 0, Width: 96, Height: 54);

        Assert.Equal(GrabAction.Move, GrabZone.Classify(tiny, new PointD(48, 27)));
    }

    [Fact]
    public void EffectiveThickness_IsTheRequestedWidthUntilTheFrameIsExtreme()
    {
        // Worth pinning down where the cap actually engages, because it is not at the
        // nominal minimum: a 16:9 frame at the 96px floor is 54 tall, and 54/3 = 18
        // still clears the requested 10.
        Assert.Equal(10, GrabZone.EffectiveThickness(Frame, GrabZone.DefaultEdgeThickness), 3);
        Assert.Equal(10, GrabZone.EffectiveThickness(new RectD(0, 0, 96, 54), GrabZone.DefaultEdgeThickness), 3);
    }

    [Fact]
    public void EffectiveThickness_CapsForAVeryShortFrame()
    {
        // An ultrawide source at the floor is the case that does trip it: 96x27
        // would otherwise give two 10px edges to a 27px axis and leave 7px of move.
        var ultrawide = new RectD(0, 0, 96, 27);

        Assert.Equal(9, GrabZone.EffectiveThickness(ultrawide, GrabZone.DefaultEdgeThickness), 3);
        Assert.Equal(GrabAction.Move, GrabZone.Classify(ultrawide, new PointD(48, 13)));
    }

    [Fact]
    public void EffectiveThickness_StaysPositiveForADegenerateFrame()
    {
        Assert.True(GrabZone.EffectiveThickness(new RectD(0, 0, 0, 0), GrabZone.DefaultEdgeThickness) > 0);
    }

    [Theory]
    [InlineData(1010, 810, GrabAction.ResizeTopLeft)]
    [InlineData(1310, 810, GrabAction.ResizeTopRight)]
    [InlineData(1010, 970, GrabAction.ResizeBottomLeft)]
    [InlineData(1310, 970, GrabAction.ResizeBottomRight)]
    [InlineData(1160, 890, GrabAction.ResizeBottomRight)]
    public void NearestCorner_PicksTheQuadrant(double x, double y, GrabAction expected)
    {
        Assert.Equal(expected, GrabZone.NearestCorner(Frame, new PointD(x, y)));
    }

    [Fact]
    public void Move_TranslatesWithoutResizing()
    {
        var moved = GrabZone.Apply(Frame, GrabAction.Move, new PointD(-40, 25), Source, MinWidth);

        Assert.Equal(960, moved.X, 3);
        Assert.Equal(825, moved.Y, 3);
        Assert.Equal(Frame.Width, moved.Width, 3);
        Assert.Equal(Frame.Height, moved.Height, 3);
    }

    [Fact]
    public void ResizeRight_AnchorsTheLeftEdge_AndHeightFollowsTheRatio()
    {
        var resized = GrabZone.Apply(Frame, GrabAction.ResizeRight, new PointD(80, 0), Source, MinWidth);

        Assert.Equal(Frame.X, resized.X, 3);
        Assert.Equal(Frame.Y, resized.Y, 3);
        Assert.Equal(400, resized.Width, 3);
        Assert.Equal(225, resized.Height, 3);
    }

    [Fact]
    public void ResizeLeft_AnchorsTheRightEdge()
    {
        var resized = GrabZone.Apply(Frame, GrabAction.ResizeLeft, new PointD(-80, 0), Source, MinWidth);

        Assert.Equal(400, resized.Width, 3);
        Assert.Equal(Frame.Right, resized.Right, 3);
    }

    [Fact]
    public void ResizeTop_AnchorsTheBottomEdge()
    {
        var resized = GrabZone.Apply(Frame, GrabAction.ResizeTop, new PointD(0, -45), Source, MinWidth);

        Assert.Equal(Frame.Bottom, resized.Bottom, 3);
        Assert.Equal(225, resized.Height, 3);
        Assert.Equal(400, resized.Width, 3);
    }

    [Fact]
    public void ResizeTopLeft_AnchorsTheOppositeCorner()
    {
        var resized = GrabZone.Apply(Frame, GrabAction.ResizeTopLeft, new PointD(-80, -10), Source, MinWidth);

        Assert.Equal(Frame.Right, resized.Right, 3);
        Assert.Equal(Frame.Bottom, resized.Bottom, 3);
        Assert.Equal(400, resized.Width, 3);
    }

    [Fact]
    public void ResizeBelowTheFloor_StopsAtTheFloor()
    {
        var resized = GrabZone.Apply(Frame, GrabAction.ResizeRight, new PointD(-5000, 0), Source, MinWidth);

        Assert.Equal(MinWidth, resized.Width, 3);
        Assert.True(resized.Height > 0);
    }

    [Fact]
    public void Apply_TakesTotalTravel_SoALongDragDoesNotAccumulateDrift()
    {
        // Both arguments are measured from the press, so replaying a drag in one step
        // or in many must land in the same place.
        var oneStep = GrabZone.Apply(Frame, GrabAction.ResizeRight, new PointD(120, 0), Source, MinWidth);

        var replayed = Frame;
        foreach (var travel in new[] { 40d, 80d, 120d })
        {
            replayed = GrabZone.Apply(Frame, GrabAction.ResizeRight, new PointD(travel, 0), Source, MinWidth);
        }

        Assert.Equal(oneStep, replayed);
    }

    [Fact]
    public void PortraitSource_ResizeKeepsThePortraitRatio()
    {
        var portrait = new SizeD(1080, 1920);

        var resized = GrabZone.Apply(Frame, GrabAction.ResizeRight, new PointD(-20, 0), portrait, MinWidth);

        Assert.Equal(300, resized.Width, 3);
        Assert.Equal(533.333, resized.Height, 3);
    }
}

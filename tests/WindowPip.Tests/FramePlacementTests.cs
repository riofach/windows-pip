using WindowPip.Config;
using WindowPip.Mirror;
using Xunit;

namespace WindowPip.Tests;

public class FramePlacementTests
{
    private static readonly RectD Screen = new(0, 0, 1920, 1080);

    [Fact]
    public void SavedAtOneScale_RestoredAtAnother_KeepsPhysicalSize()
    {
        // 320 device pixels at 100% is 320 logical, which must come back as 480 device
        // pixels at 150% to occupy the same amount of glass (R17).
        var saved = FramePlacement.ToConfig(new RectD(100, 100, 320, 180), dpiScale: 1.0, displayId: "x");

        var restored = FramePlacement.FromConfig(saved, dpiScale: 1.5, new RectD(0, 0, 2880, 1620));

        Assert.Equal(480, restored.Width, 3);
        Assert.Equal(270, restored.Height, 3);
    }

    [Fact]
    public void RoundTripAtTheSameScale_IsIdentity()
    {
        var original = new RectD(1500, 800, 320, 180);

        var restored = FramePlacement.FromConfig(
            FramePlacement.ToConfig(original, 1.0, "x"),
            1.0,
            Screen);

        Assert.Equal(original, restored);
    }

    [Fact]
    public void ConfigIsStoredInLogicalUnits_NotDevicePixels()
    {
        // The bug this prevents is invisible at 100%, so it gets an explicit test.
        var config = FramePlacement.ToConfig(new RectD(300, 150, 480, 270), dpiScale: 1.5, displayId: "x");

        Assert.Equal(200, config.X, 3);
        Assert.Equal(100, config.Y, 3);
        Assert.Equal(320, config.Width, 3);
        Assert.Equal(180, config.Height, 3);
    }

    [Fact]
    public void PositionEntirelyOffScreen_ComesBackFullyVisible()
    {
        var saved = new FrameGeometryConfig { X = 5000, Y = 4000, Width = 320, Height = 180 };

        var restored = FramePlacement.FromConfig(saved, 1.0, Screen);

        Assert.Equal(Screen.Right - 320, restored.X, 3);
        Assert.Equal(Screen.Bottom - 180, restored.Y, 3);
    }

    [Fact]
    public void PositionPartiallyOffScreen_ComesBackFullyVisible()
    {
        // U7 wants fully visible on restore, which is stricter than the live-drag
        // clamp: nobody is holding the frame here, so a half-off frame reads as the
        // tool having lost track of itself.
        var saved = new FrameGeometryConfig { X = 1800, Y = 1000, Width = 320, Height = 180 };

        var restored = FramePlacement.FromConfig(saved, 1.0, Screen);

        Assert.Equal(1600, restored.X, 3);
        Assert.Equal(900, restored.Y, 3);
    }

    [Fact]
    public void NegativeOriginDisplay_IsRestoredOntoThatDisplay()
    {
        // A monitor placed to the left of the primary has negative coordinates, and a
        // frame saved there must not be dragged back onto the primary.
        var left = new RectD(-1920, 0, 1920, 1080);
        var saved = new FrameGeometryConfig { X = -1800, Y = 100, Width = 320, Height = 180 };

        var restored = FramePlacement.FromConfig(saved, 1.0, left);

        Assert.Equal(-1800, restored.X, 3);
        Assert.True(restored.X >= left.X);
    }

    [Fact]
    public void FallbackToADifferentDisplay_PlacesTheFrameOnIt()
    {
        // Saved coordinates belong to the desktop, so a frame from a monitor that has
        // been unplugged carries coordinates pointing at nothing. Containment against
        // the fallback display is what rescues it.
        var saved = new FrameGeometryConfig { X = 3800, Y = 900, Width = 320, Height = 180 };

        var restored = FramePlacement.FromConfig(saved, 1.0, Screen);

        Assert.True(restored.X >= Screen.X && restored.Right <= Screen.Right);
        Assert.True(restored.Y >= Screen.Y && restored.Bottom <= Screen.Bottom);
    }

    [Fact]
    public void FrameLargerThanTheDisplay_AlignsToTheTopLeft()
    {
        var small = new RectD(0, 0, 200, 120);
        var saved = new FrameGeometryConfig { X = 500, Y = 500, Width = 640, Height = 360 };

        var restored = FramePlacement.FromConfig(saved, 1.0, small);

        Assert.Equal(0, restored.X, 3);
        Assert.Equal(0, restored.Y, 3);
    }

    [Theory]
    [InlineData(0, 180)]
    [InlineData(320, 0)]
    public void ZeroSizedConfig_IsRejected(double width, double height)
    {
        // A config written before the frame was ever shown would otherwise restore an
        // invisible frame that cannot be grabbed back.
        Assert.False(FramePlacement.IsUsable(new FrameGeometryConfig { Width = width, Height = height }));
    }

    [Fact]
    public void AbsentConfig_IsRejected()
    {
        Assert.False(FramePlacement.IsUsable(null));
    }

    [Fact]
    public void UsableConfig_IsAccepted()
    {
        Assert.True(FramePlacement.IsUsable(new FrameGeometryConfig { Width = 320, Height = 180 }));
    }

    [Fact]
    public void ContainInBounds_LeavesAFullyVisibleFrameAlone()
    {
        var frame = new RectD(100, 100, 320, 180);

        Assert.Equal(frame, FrameGeometry.ContainInBounds(frame, Screen));
    }
}

/// <summary>
/// These touch the real display configuration. There is no CI for this repo and the
/// app cannot run without a display, so requiring one is not a portability problem.
/// </summary>
public class DisplayIdentityTests
{
    [Fact]
    public void IdentityForTheDefaultDisplay_ResolvesBackToAWorkArea()
    {
        // A null window resolves to the nearest monitor, which exercises the whole
        // walk -- window to monitor to GDI name to display-config path -- without
        // needing a window of our own.
        var id = DisplayIdentity.ForWindow(IntPtr.Zero);

        Assert.False(string.IsNullOrWhiteSpace(id));

        var area = DisplayIdentity.Find(id)?.WorkArea;

        Assert.NotNull(area);
        Assert.True(area!.Value.Width > 0);
        Assert.True(area.Value.Height > 0);
    }

    [Fact]
    public void IdentityIsNotADeviceNameOrAnIndex()
    {
        // KTD7 forbids both, because they are positions in an enumeration and
        // reshuffle on exactly the dock and replug events R17 exists to survive.
        var id = DisplayIdentity.ForWindow(IntPtr.Zero);

        Assert.DoesNotContain(@"\\.\DISPLAY", id);
        Assert.False(int.TryParse(id, out _));
    }

    [Fact]
    public void UnknownIdentity_HasNoWorkArea()
    {
        Assert.Null(DisplayIdentity.Find(@"\\?\DISPLAY#NOTREAL#0000#{unattached}"));
    }

    [Fact]
    public void Primary_HasAPositiveAreaAndScale()
    {
        var primary = DisplayIdentity.Primary();

        Assert.True(primary.WorkArea.Width > 0);
        Assert.True(primary.WorkArea.Height > 0);

        // Read from the monitor, not from any window. A zero or negative scale would
        // collapse every restored frame to nothing.
        Assert.True(primary.Scale > 0);
    }
}

public class FrameGeometryConfigLoadTests
{
    [Fact]
    public void AConfigFileCarryingAFrameBlock_LoadsIt()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "frame": { "x": 1400, "y": 700, "width": 320, "height": 180, "displayId": null }
            }
            """;

        var config = ConfigStore.Deserialize(json);

        Assert.NotNull(config.Frame);
        Assert.Equal(1400, config.Frame!.X, 3);
        Assert.Equal(320, config.Frame.Width, 3);
        Assert.True(FramePlacement.IsUsable(config.Frame));
    }

    [Fact]
    public void U2EraConfigWithNoFrameBlock_StillLoads()
    {
        var config = ConfigStore.Deserialize("""{"schemaVersion":1,"summonHotkey":"Ctrl+Alt+P"}""");

        Assert.Null(config.Frame);
        Assert.Equal("Ctrl+Alt+P", config.SummonHotkey);
    }
}

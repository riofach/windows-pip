using WindowPip.Mirror;
using Xunit;

namespace WindowPip.Tests;

public class SourceStateTests
{
    private static SourceProbe Alive(bool visible = true, bool iconic = false, bool cloaked = false) =>
        new(IsWindow: true, IsVisible: visible, IsIconic: iconic, IsCloaked: cloaked, Size: new SizeD(1920, 1080));

    [Fact]
    public void AliveAndVisible_IsLive()
    {
        Assert.Equal(MirrorState.Live, SourceState.Classify(Alive()));
    }

    [Fact]
    public void Iconic_IsNotUpdating()
    {
        // R18: the frame stays and reports that the image stopped, because the
        // compositor keeps the last surface and a frozen image looks live.
        Assert.Equal(MirrorState.NotUpdating, SourceState.Classify(Alive(iconic: true)));
    }

    [Fact]
    public void NotAWindow_IsGone()
    {
        var probe = new SourceProbe(IsWindow: false, IsVisible: false, IsIconic: false, IsCloaked: false, Size: default);

        Assert.Equal(MirrorState.Gone, SourceState.Classify(probe));
    }

    [Fact]
    public void CloakedButNotIconic_IsNotUpdating()
    {
        // A suspended store app, or one on another virtual desktop: still a window,
        // still able to come back, but producing no frames.
        Assert.Equal(MirrorState.NotUpdating, SourceState.Classify(Alive(cloaked: true)));
    }

    [Fact]
    public void HiddenButAlive_IsNotUpdating()
    {
        Assert.Equal(MirrorState.NotUpdating, SourceState.Classify(Alive(visible: false)));
    }

    [Fact]
    public void AspectRatioChanged_IgnoresRoundingWobble()
    {
        var before = new SizeD(1920, 1080);
        var after = new SizeD(1921, 1080);

        Assert.False(SourceState.AspectRatioChanged(before, after));
    }

    [Fact]
    public void AspectRatioChanged_DetectsLandscapeToPortrait()
    {
        Assert.True(SourceState.AspectRatioChanged(new SizeD(1920, 1080), new SizeD(1080, 1920)));
    }

    [Fact]
    public void AspectRatioChanged_IsFalseWhenEitherSizeIsDegenerate()
    {
        Assert.False(SourceState.AspectRatioChanged(default, new SizeD(1920, 1080)));
        Assert.False(SourceState.AspectRatioChanged(new SizeD(1920, 1080), default));
    }
}

public class TrayStatusTextTests
{
    [Fact]
    public void Live_NamesTheSource()
    {
        Assert.Contains("mpv", TrayStatusText.For("mpv - video.mkv", MirrorState.Live));
    }

    [Fact]
    public void NotUpdating_ReadsDifferentlyFromLive()
    {
        var live = TrayStatusText.For("mpv", MirrorState.Live);
        var stalled = TrayStatusText.For("mpv", MirrorState.NotUpdating);

        Assert.NotEqual(live, stalled);
        Assert.Contains("not updating", stalled, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LongTitle_TruncatesToTheShellBuffer()
    {
        var title = new string('x', 500);

        var text = TrayStatusText.For(title, MirrorState.Live);

        Assert.Equal(TrayStatusText.MaxLength, text.Length);
    }

    [Fact]
    public void IdleAndGone_BothReadAsIdle()
    {
        Assert.Equal(TrayStatusText.For(null, MirrorState.Idle), TrayStatusText.For("mpv", MirrorState.Gone));
    }

    [Fact]
    public void Live_WithNoTitle_StillReportsMirroring()
    {
        Assert.Contains("mirroring", TrayStatusText.For(null, MirrorState.Live), StringComparison.OrdinalIgnoreCase);
    }
}

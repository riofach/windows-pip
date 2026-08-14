namespace WindowPip.Mirror;

/// <summary>What the mirror is currently doing.</summary>
public enum MirrorState
{
    /// <summary>Nothing attached.</summary>
    Idle,

    /// <summary>Attached and receiving updates.</summary>
    Live,

    /// <summary>
    /// Attached, but the source stopped producing frames. The compositor keeps the
    /// source's last known surface, so the frame shows a convincing frozen image
    /// rather than going blank -- which is exactly why this state has to be
    /// reported rather than left to look live (R18).
    /// </summary>
    NotUpdating,

    /// <summary>The source window no longer exists.</summary>
    Gone,
}

/// <summary>
/// A snapshot of the source window, gathered by <see cref="SourceWatcher"/>.
/// Plain data so classification stays pure and testable.
/// </summary>
public readonly record struct SourceProbe(
    bool IsWindow,
    bool IsVisible,
    bool IsIconic,
    bool IsCloaked,
    SizeD Size);

public static class SourceState
{
    /// <summary>
    /// Turns a probe into a state. Cloaked-but-not-minimised is treated as
    /// not-updating rather than gone: a suspended store app still has a window and
    /// can come back, but it is not producing frames while cloaked.
    /// </summary>
    public static MirrorState Classify(SourceProbe probe)
    {
        if (!probe.IsWindow)
        {
            return MirrorState.Gone;
        }

        if (probe.IsIconic || probe.IsCloaked || !probe.IsVisible)
        {
            return MirrorState.NotUpdating;
        }

        return MirrorState.Live;
    }

    /// <summary>
    /// True when the source changed shape enough to re-apply KTD11. A tolerance
    /// keeps a one-pixel rounding wobble from re-shaping the frame every tick.
    /// </summary>
    public static bool AspectRatioChanged(SizeD previous, SizeD current, double tolerance = 0.01)
    {
        if (previous.IsEmpty || current.IsEmpty)
        {
            return false;
        }

        return Math.Abs(previous.AspectRatio - current.AspectRatio) > tolerance;
    }
}

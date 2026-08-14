namespace WindowPip.Mirror;

/// <summary>A size in logical units.</summary>
public readonly record struct SizeD(double Width, double Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Width divided by height, or 16:9 when the size is degenerate.</summary>
    public double AspectRatio => IsEmpty ? 16d / 9d : Width / Height;
}

/// <summary>A rectangle in logical units.</summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public SizeD Size => new(Width, Height);
}

/// <summary>
/// All frame-shape arithmetic, kept pure so it can be tested without a window.
/// </summary>
/// <remarks>
/// This decides the frame's outer shape only. The compositor letterboxes the
/// mirror inside the destination rectangle on its own, so a mismatch here shows up
/// as bars rather than a stretched image -- a useful signal that this maths is
/// wrong, not something to compensate for.
/// </remarks>
public static class FrameGeometry
{
    /// <summary>
    /// Snaps a requested size to the source's aspect ratio. Width drives, because
    /// the frame lives in a screen corner where horizontal room is scarcer (KTD11).
    /// </summary>
    public static SizeD Fit(SizeD source, SizeD requested, double minWidth)
    {
        var width = Math.Max(requested.Width, minWidth);
        var height = width / source.AspectRatio;

        return new SizeD(width, height);
    }

    /// <summary>
    /// Re-shapes the frame for a new source, on a swap or when the source itself
    /// changes shape while mirrored. Position and width survive; height follows the
    /// new aspect ratio (KTD11, AE6).
    /// </summary>
    public static RectD ReshapeForSource(RectD current, SizeD newSource, double minWidth)
    {
        var size = Fit(newSource, current.Size, minWidth);

        return current with { Width = size.Width, Height = size.Height };
    }

    /// <summary>
    /// Nudges a rectangle back until at least <paramref name="minVisible"/> logical
    /// units overlap the given bounds on each axis. Applied during live drag as well
    /// as at restore: the frame is non-activating and does not appear in Alt+Tab, so
    /// one pushed off every display is unreachable until the app restarts.
    /// </summary>
    public static RectD ClampIntoBounds(RectD frame, RectD bounds, double minVisible = 32)
    {
        var visible = Math.Min(minVisible, Math.Min(frame.Width, frame.Height));

        var x = Math.Clamp(frame.X, bounds.X - frame.Width + visible, bounds.Right - visible);
        var y = Math.Clamp(frame.Y, bounds.Y - frame.Height + visible, bounds.Bottom - visible);

        return frame with { X = x, Y = y };
    }

    /// <summary>
    /// Rescales a rectangle between display scale factors, so the frame keeps its
    /// physical size when it moves to a differently-scaled monitor (R17).
    /// </summary>
    public static RectD Rescale(RectD frame, double fromScale, double toScale)
    {
        if (fromScale <= 0 || toScale <= 0 || Math.Abs(fromScale - toScale) < double.Epsilon)
        {
            return frame;
        }

        var factor = toScale / fromScale;

        return frame with { Width = frame.Width * factor, Height = frame.Height * factor };
    }
}

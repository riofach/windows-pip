namespace WindowPip.Mirror;

/// <summary>A size in logical units.</summary>
public readonly record struct SizeD(double Width, double Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Width divided by height, or 16:9 when the size is degenerate.</summary>
    public double AspectRatio => IsEmpty ? 16d / 9d : Width / Height;
}

/// <summary>A point, in the same units as the <see cref="RectD"/> it is compared against.</summary>
public readonly record struct PointD(double X, double Y)
{
    public static PointD operator -(PointD a, PointD b) => new(a.X - b.X, a.Y - b.Y);
}

/// <summary>
/// A rectangle. The units are the caller's: the frame's live geometry is device
/// pixels, because that is what <c>SetWindowPos</c> and <c>GetCursorPos</c> both
/// speak, while <see cref="Config.FrameGeometryConfig"/> persists the same shape in
/// logical units so it survives a move to a differently-scaled display (KTD7).
/// </summary>
/// <remarks>
/// Anything that mixes the two must convert explicitly, and the conversion is always
/// the frame's current scale factor. <see cref="MirrorController"/> is the worked
/// example: the configured minimum width is logical, so it is multiplied by
/// <c>DpiScale</c> before meeting a device-pixel rectangle. Getting this wrong is
/// invisible on a 100% display, which is exactly why it is written down here.
/// </remarks>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public SizeD Size => new(Width, Height);

    /// <summary>
    /// Half-open on the right and bottom edges, so adjacent rectangles never both
    /// claim the same pixel.
    /// </summary>
    public bool Contains(PointD point) =>
        point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;

    /// <summary>Grows the rectangle by <paramref name="margin"/> on every side.</summary>
    public RectD Inflate(double margin) =>
        new(X - margin, Y - margin, Width + (margin * 2), Height + (margin * 2));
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
    /// Pulls a rectangle wholly inside the given bounds, used when restoring a saved
    /// position rather than during a drag.
    /// </summary>
    /// <remarks>
    /// Deliberately stricter than <see cref="ClampIntoBounds"/>, and the difference is
    /// the requirement rather than taste. While dragging, hanging the frame off a
    /// screen edge is something the user is doing on purpose and only needs to be
    /// stopped short of losing it entirely. On restore nobody is holding it, and a
    /// frame that comes back half off the edge reads as the tool having lost track of
    /// itself. U7 asks for fully visible; U6's live drag asks for merely reachable.
    /// <para>
    /// A frame larger than the bounds is aligned to the top-left rather than pushed
    /// off the opposite edge, so the part that survives is the part with the content.
    /// </para>
    /// </remarks>
    public static RectD ContainInBounds(RectD frame, RectD bounds)
    {
        var x = Math.Max(bounds.X, Math.Min(frame.X, bounds.Right - frame.Width));
        var y = Math.Max(bounds.Y, Math.Min(frame.Y, bounds.Bottom - frame.Height));

        return frame with { X = x, Y = y };
    }

    // Rescale(frame, fromScale, toScale) lived here and has been removed in U7, not
    // because it was wrong but because nothing can call it any more. It existed to
    // keep the frame's physical size across a change of display scale, and both places
    // that needed doing turned out to have a better source of the answer than
    // arithmetic: a live scale change arrives as WM_DPICHANGED carrying the rectangle
    // the system suggests, which is the same computation already done and correct at
    // fractional scale factors, and a restore multiplies stored logical units by the
    // target display's own scale rather than converting between two scales at all.
}

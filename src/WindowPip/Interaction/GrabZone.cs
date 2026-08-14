using WindowPip.Mirror;

namespace WindowPip.Interaction;

/// <summary>What a drag started at a given point will do to the frame.</summary>
public enum GrabAction
{
    Move,
    ResizeLeft,
    ResizeRight,
    ResizeTop,
    ResizeBottom,
    ResizeTopLeft,
    ResizeTopRight,
    ResizeBottomLeft,
    ResizeBottomRight,
}

/// <summary>
/// Turns a point on the frame into the thing a drag from there should do, and applies
/// the result. Pure: no window is touched here, so every rule below is testable.
/// </summary>
/// <remarks>
/// The frame has no sizing border -- resizing is driven by the app while the grab
/// modifier is held (KTD9) -- so the edge and corner zones that a normal window gets
/// from the window manager have to be described here instead.
/// <para>
/// Two gestures, because one is not enough at both ends of the size range. The
/// primary button reads the zone under it, which is the familiar window-manager
/// behaviour. The secondary button resizes from the nearest corner wherever it is
/// pressed, which is what keeps a frame shrunk into a screen corner adjustable after
/// its edge zones have collapsed (R6, AE3).
/// </para>
/// </remarks>
public static class GrabZone
{
    /// <summary>Edge zone width in device pixels, before the small-frame cap.</summary>
    public const double DefaultEdgeThickness = 10;

    /// <summary>
    /// The edge zone never eats more than a third of either axis, so a move region
    /// always survives no matter how small the frame gets. Without the cap, opposing
    /// edge zones meet at around 60 px and the frame becomes impossible to move --
    /// which is precisely the size AE3 cares about.
    /// </summary>
    public static double EffectiveThickness(RectD frame, double requested) =>
        Math.Max(1, Math.Min(requested, Math.Min(frame.Width, frame.Height) / 3));

    /// <summary>Classifies a primary-button press at <paramref name="point"/>.</summary>
    public static GrabAction Classify(RectD frame, PointD point, double edgeThickness = DefaultEdgeThickness)
    {
        var t = EffectiveThickness(frame, edgeThickness);

        var left = point.X < frame.X + t;
        var right = point.X >= frame.Right - t;
        var top = point.Y < frame.Y + t;
        var bottom = point.Y >= frame.Bottom - t;

        return (left, right, top, bottom) switch
        {
            (true, _, true, _) => GrabAction.ResizeTopLeft,
            (_, true, true, _) => GrabAction.ResizeTopRight,
            (true, _, _, true) => GrabAction.ResizeBottomLeft,
            (_, true, _, true) => GrabAction.ResizeBottomRight,
            (true, _, _, _) => GrabAction.ResizeLeft,
            (_, true, _, _) => GrabAction.ResizeRight,
            (_, _, true, _) => GrabAction.ResizeTop,
            (_, _, _, true) => GrabAction.ResizeBottom,
            _ => GrabAction.Move,
        };
    }

    /// <summary>
    /// Classifies a secondary-button press: always a corner resize, chosen as the
    /// corner the press is nearest. Size-independent by construction.
    /// </summary>
    public static GrabAction NearestCorner(RectD frame, PointD point)
    {
        var left = point.X < frame.X + (frame.Width / 2);
        var top = point.Y < frame.Y + (frame.Height / 2);

        return (left, top) switch
        {
            (true, true) => GrabAction.ResizeTopLeft,
            (false, true) => GrabAction.ResizeTopRight,
            (true, false) => GrabAction.ResizeBottomLeft,
            (false, false) => GrabAction.ResizeBottomRight,
        };
    }

    /// <summary>
    /// Applies a drag. <paramref name="start"/> is the frame as it stood when the
    /// button went down and <paramref name="delta"/> is the total travel since, so
    /// the result never accumulates rounding across a long drag.
    /// </summary>
    /// <remarks>
    /// Width drives and height follows the source's aspect ratio (KTD11), so a
    /// vertical-only edge is converted to an equivalent width change rather than
    /// being allowed to stretch the frame off-ratio. The edge opposite the one being
    /// dragged is the anchor and stays put, which is what makes a resize feel like it
    /// is pulling that edge rather than moving the whole frame.
    /// </remarks>
    public static RectD Apply(
        RectD start,
        GrabAction action,
        PointD delta,
        SizeD source,
        double minWidth)
    {
        if (action == GrabAction.Move)
        {
            return start with { X = start.X + delta.X, Y = start.Y + delta.Y };
        }

        var width = action switch
        {
            GrabAction.ResizeLeft or GrabAction.ResizeTopLeft or GrabAction.ResizeBottomLeft =>
                start.Width - delta.X,
            GrabAction.ResizeRight or GrabAction.ResizeTopRight or GrabAction.ResizeBottomRight =>
                start.Width + delta.X,

            // No horizontal component to read, so the vertical travel becomes the
            // width change that produces it at the current ratio.
            GrabAction.ResizeTop => (start.Height - delta.Y) * source.AspectRatio,
            GrabAction.ResizeBottom => (start.Height + delta.Y) * source.AspectRatio,

            _ => start.Width,
        };

        var size = FrameGeometry.Fit(source, start.Size with { Width = width }, minWidth);

        var anchorRight = action is GrabAction.ResizeLeft
            or GrabAction.ResizeTopLeft
            or GrabAction.ResizeBottomLeft;

        var anchorBottom = action is GrabAction.ResizeTop
            or GrabAction.ResizeTopLeft
            or GrabAction.ResizeTopRight;

        return new RectD(
            anchorRight ? start.Right - size.Width : start.X,
            anchorBottom ? start.Bottom - size.Height : start.Y,
            size.Width,
            size.Height);
    }
}

using WindowPip.Config;

namespace WindowPip.Mirror;

/// <summary>
/// Converts between the frame's live geometry and the form that is written to disk,
/// and decides where a saved frame reappears. Pure, so the rules survive being tested
/// without a display attached (R15, R17, KTD7).
/// </summary>
/// <remarks>
/// The whole point of this class is the unit change. Live geometry is device pixels,
/// because that is what the window manager speaks. Saved geometry is logical units
/// plus the identity of the display it belonged to, because device pixels mean
/// different physical sizes on differently-scaled displays and would silently resize
/// the frame the first time it came back on the other monitor.
/// </remarks>
public static class FramePlacement
{
    /// <summary>Captures live geometry for saving.</summary>
    public static FrameGeometryConfig ToConfig(RectD bounds, double dpiScale, string? displayId)
    {
        var scale = dpiScale > 0 ? dpiScale : 1.0;

        return new FrameGeometryConfig
        {
            X = bounds.X / scale,
            Y = bounds.Y / scale,
            Width = bounds.Width / scale,
            Height = bounds.Height / scale,
            DisplayId = displayId,
        };
    }

    /// <summary>
    /// Turns saved geometry back into a live rectangle on <paramref name="displayBounds"/>,
    /// which is the recorded display when it is still attached and the primary one when
    /// it is not.
    /// </summary>
    /// <remarks>
    /// The saved position is relative to the desktop rather than to the display, so a
    /// fallback to a different display would otherwise place the frame at coordinates
    /// belonging to a monitor that is no longer there. Containment does the work: an
    /// out-of-range position lands on the target display rather than in the void.
    /// </remarks>
    public static RectD FromConfig(FrameGeometryConfig config, double dpiScale, RectD displayBounds)
    {
        var scale = dpiScale > 0 ? dpiScale : 1.0;

        var restored = new RectD(
            config.X * scale,
            config.Y * scale,
            config.Width * scale,
            config.Height * scale);

        return FrameGeometry.ContainInBounds(restored, displayBounds);
    }

    /// <summary>
    /// Whether a saved rectangle is usable at all. A config written before the frame
    /// was ever shown, or hand-edited to nonsense, must not produce a zero-sized frame
    /// that is invisible and cannot be grabbed.
    /// </summary>
    public static bool IsUsable(FrameGeometryConfig? config) =>
        config is { Width: > 0, Height: > 0 };
}

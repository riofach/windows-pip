using WindowPip.Mirror;

namespace WindowPip.Interaction;

/// <summary>
/// Decides the pointer state from a full reading of current conditions. Pure and
/// level-triggered (KTD10): it is handed what is true now and returns what the state
/// should be, never "what changed".
/// </summary>
/// <remarks>
/// Level-triggering is what makes the frame unable to stay stuck in a grabbable
/// state. If the user alt-tabs away mid-grab the modifier release is never seen as an
/// event, but the very next sample simply reads "modifier up, no button down" and the
/// machine falls back to <see cref="PointerState.Outside"/> on its own. An
/// edge-triggered machine would have to be told, and would hang when it was not.
/// </remarks>
public static class PointerStateMachine
{
    /// <summary>
    /// How far past the frame edge the pointer must travel before the state flips
    /// back out, in device pixels. Entering uses the true edge; leaving uses the
    /// inflated one, so a pointer resting exactly on the boundary cannot chatter
    /// between two states on alternate ticks.
    /// </summary>
    public const double DefaultHysteresis = 4;

    public static PointerState Next(
        PointerState current,
        CursorSample sample,
        RectD frame,
        double hysteresis = DefaultHysteresis)
    {
        if (current == PointerState.Grabbed)
        {
            // A button is down, so a drag is under way. Neither the modifier coming up
            // nor the pointer leaving the frame may drop the grab: the frame is moving
            // with the pointer, and letting go mid-drag would strand it (KTD4).
            if (sample.AnyButtonDown)
            {
                return PointerState.Grabbed;
            }

            if (sample.ModifierDown)
            {
                return PointerState.Grabbed;
            }

            // Modifier up and nothing held: fall back to wherever the pointer is.
            return InBounds(current, sample.Position, frame, hysteresis)
                ? PointerState.Inside
                : PointerState.Outside;
        }

        if (!InBounds(current, sample.Position, frame, hysteresis))
        {
            return PointerState.Outside;
        }

        // Grabbing is only reachable from Inside. A pointer that arrives with the
        // modifier already held therefore lands on Inside first and grabs on the next
        // sample -- which is the point: entering a window should not be able to
        // capture input from whatever the user was actually doing.
        return current == PointerState.Inside && sample.ModifierDown
            ? PointerState.Grabbed
            : PointerState.Inside;
    }

    /// <summary>
    /// Whether the hover indicator should be on screen. Derived, never stored (KTD10).
    /// </summary>
    /// <remarks>
    /// Shown while grabbed as well as while merely hovering: during a drag the
    /// indicator is the only feedback that the frame is the thing being moved. Below
    /// the threshold nothing is drawn at all, because on a frame that small the
    /// indicator would cover the mirror it is meant to annotate (R9, AE3).
    /// </remarks>
    public static bool ControlsShown(PointerState state, double frameWidth, double thresholdWidth) =>
        state is PointerState.Inside or PointerState.Grabbed
        && frameWidth >= thresholdWidth;

    private static bool InBounds(PointerState current, PointD position, RectD frame, double hysteresis) =>
        current == PointerState.Outside
            ? frame.Contains(position)
            : frame.Inflate(hysteresis).Contains(position);
}

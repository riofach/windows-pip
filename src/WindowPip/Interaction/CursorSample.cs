using WindowPip.Mirror;

namespace WindowPip.Interaction;

/// <summary>Where the pointer stands in relation to the frame (KTD10).</summary>
/// <remarks>
/// Three states, not four. Whether the hover indicator is showing is *derived* from
/// being on the frame and the frame being large enough -- see
/// <see cref="PointerStateMachine.ControlsShown"/>. Modelling it as a fourth state
/// would make "the frame can never stay grabbable" an observation instead of a
/// provable invariant.
/// </remarks>
public enum PointerState
{
    /// <summary>Pointer is away from the frame. The frame is click-through.</summary>
    Outside,

    /// <summary>Pointer is on the frame but the modifier is up. Still click-through.</summary>
    Inside,

    /// <summary>The modifier is held: the frame accepts input and can be moved or resized.</summary>
    Grabbed,
}

/// <summary>
/// One reading of the world, taken by <see cref="CursorPoller"/>. Everything the
/// state machine needs, so the machine itself never calls Win32 and stays testable.
/// </summary>
/// <param name="Position">Cursor position in device pixels, screen coordinates.</param>
/// <param name="ModifierDown">Whether the configured grab modifier is held.</param>
/// <param name="LeftButtonDown">Primary button, used for move and edge resize.</param>
/// <param name="RightButtonDown">Secondary button, used for resize from anywhere.</param>
public readonly record struct CursorSample(
    PointD Position,
    bool ModifierDown,
    bool LeftButtonDown,
    bool RightButtonDown)
{
    /// <summary>
    /// A drag is in progress under either button. This is what keeps a grab alive
    /// when the user releases the modifier mid-drag (KTD4).
    /// </summary>
    public bool AnyButtonDown => LeftButtonDown || RightButtonDown;
}

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using WindowPip.Config;
using WindowPip.Mirror;
using WindowPip.Overlay;

namespace WindowPip.Interaction;

/// <summary>
/// The only thing that commands. It reads samples, asks the state machine what the
/// state is, and is the sole caller of the frame's input transparency and the
/// overlay's visibility.
/// </summary>
/// <remarks>
/// Sensing, deciding and acting are three different jobs here: <see cref="CursorPoller"/>
/// senses, <see cref="PointerStateMachine"/> and <see cref="GrabZone"/> decide, and
/// this acts. Nothing else in the app touches the frame's style bits.
/// <para>
/// Input arrives by two routes, deliberately. Hover comes from polling, because a
/// click-through window receives nothing. The drag comes from real window messages,
/// because by the time a drag is possible the frame is no longer click-through and is
/// receiving input properly -- and a drag stepped forward at the 100 ms poll rate
/// would run at ten frames a second.
/// </para>
/// </remarks>
internal sealed class FrameInteractionController : IDisposable
{
    private const uint WmSetCursor = 0x0020;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonDown = 0x0204;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmCaptureChanged = 0x0215;

    private readonly FrameWindow _frame;
    private readonly OverlayWindow _overlay;
    private readonly AppConfig _config;
    private readonly Func<SizeD> _sourceSize;
    private readonly CursorPoller _poller = new();

    private PointerState _state = PointerState.Outside;
    private bool _controlsShown;
    private Drag? _drag;
    private bool _disposed;

    public FrameInteractionController(
        FrameWindow frame,
        OverlayWindow overlay,
        AppConfig config,
        Func<SizeD> sourceSize)
    {
        _frame = frame;
        _overlay = overlay;
        _config = config;
        _sourceSize = sourceSize;

        _poller.Sampled += OnSampled;
        _frame.GeometryChanged += OnGeometryChanged;
        _frame.Messages = OnFrameMessage;
    }

    /// <summary>
    /// Begins watching, which only happens once a mirror is live. With nothing
    /// attached there is no frame to hover and the app runs with no timer at all.
    /// </summary>
    public void Start(string? sourceTitle)
    {
        _overlay.SetCaption(sourceTitle);
        ApplyState(PointerState.Outside, force: true);
        _poller.Start(GrabModifier.ParseOrDefault(_config.GrabModifier, AppConfig.DefaultGrabModifier), _frame.Bounds);
    }

    public void Stop()
    {
        _poller.Stop();
        EndDrag();
        ApplyState(PointerState.Outside, force: true);
    }

    private void OnSampled(CursorSample sample)
    {
        // A drag that this controller started is authoritative over what the keyboard
        // API reports about the buttons. GetAsyncKeyState answers about the physical
        // left button, which is the wrong one for a user who has swapped them, and
        // being wrong here would restore click-through in the middle of a drag --
        // exactly the failure KTD4's "no button down" clause exists to prevent.
        var observed = _drag is null
            ? sample
            : sample with { LeftButtonDown = true };

        ApplyState(PointerStateMachine.Next(_state, observed, _frame.Bounds));
    }

    private void ApplyState(PointerState next, bool force = false)
    {
        var stateChanged = next != _state || force;
        _state = next;

        if (stateChanged)
        {
            // Grabbed is the only state in which the frame accepts input. Everywhere
            // else a click belongs to whatever is underneath (R8, AE4).
            _frame.SetInputTransparent(next != PointerState.Grabbed);

            if (next != PointerState.Grabbed)
            {
                EndDrag();
            }
        }

        var shouldShow = PointerStateMachine.ControlsShown(
            next,
            _frame.Bounds.Width,
            _config.ControlThresholdWidth * _frame.DpiScale);

        if (shouldShow == _controlsShown && !force)
        {
            return;
        }

        _controlsShown = shouldShow;

        if (shouldShow)
        {
            _overlay.Show(_frame.Bounds);
        }
        else
        {
            _overlay.Hide();
        }
    }

    private void OnGeometryChanged(RectD bounds)
    {
        _poller.SetFrame(bounds);

        if (_controlsShown)
        {
            _overlay.SetBounds(bounds);
        }
    }

    private bool OnFrameMessage(uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WmSetCursor when _state == PointerState.Grabbed:
                SetCursorForZone();
                return true;

            case WmLButtonDown when _state == PointerState.Grabbed:
                BeginDrag(primary: true);
                return true;

            case WmRButtonDown when _state == PointerState.Grabbed:
                BeginDrag(primary: false);
                return true;

            case WmMouseMove when _drag is { } drag:
                ContinueDrag(drag);
                return true;

            case WmLButtonUp or WmRButtonUp or WmCaptureChanged when _drag is not null:
                EndDrag();
                return true;

            default:
                return false;
        }
    }

    private void BeginDrag(bool primary)
    {
        if (!TryGetCursor(out var cursor))
        {
            return;
        }

        var bounds = _frame.Bounds;

        // The primary button reads the zone under it; the secondary always resizes
        // from the nearest corner, which is what stays usable once the frame is too
        // small to have meaningful edge zones (AE3).
        var action = primary
            ? GrabZone.Classify(bounds, cursor, GrabZone.DefaultEdgeThickness * _frame.DpiScale)
            : GrabZone.NearestCorner(bounds, cursor);

        _drag = new Drag(action, cursor, bounds);
        _frame.CaptureMouse();
    }

    private void ContinueDrag(Drag drag)
    {
        if (!TryGetCursor(out var cursor))
        {
            return;
        }

        // Both arguments are measured from the press rather than from the last move,
        // so a long drag cannot accumulate rounding error.
        var moved = GrabZone.Apply(
            drag.StartFrame,
            drag.Action,
            cursor - drag.StartCursor,
            _sourceSize(),
            _config.MinFrameWidth * _frame.DpiScale);

        // Containment during the drag, not only at restore. The frame is
        // non-activating and absent from Alt+Tab, so one pushed past every display
        // would be unreachable until the app restarts.
        _frame.SetBounds(FrameGeometry.ClampIntoBounds(moved, VirtualScreen()));
    }

    /// <summary>
    /// Raised when a move or resize finishes. Persisting on this rather than on every
    /// geometry change is the difference between one file write per drag and one per
    /// mouse movement.
    /// </summary>
    public event Action? DragCompleted;

    private void EndDrag()
    {
        if (_drag is null)
        {
            return;
        }

        _drag = null;
        FrameWindow.ReleaseMouse();
        DragCompleted?.Invoke();
    }

    private void SetCursorForZone()
    {
        if (!TryGetCursor(out var cursor))
        {
            return;
        }

        // Mid-drag the shape must stay whatever the drag is doing, or pulling an edge
        // past the frame's middle would flip the cursor under the user's hand.
        var action = _drag?.Action
            ?? GrabZone.Classify(_frame.Bounds, cursor, GrabZone.DefaultEdgeThickness * _frame.DpiScale);

        var shape = action switch
        {
            GrabAction.ResizeLeft or GrabAction.ResizeRight => PInvoke.IDC_SIZEWE,
            GrabAction.ResizeTop or GrabAction.ResizeBottom => PInvoke.IDC_SIZENS,
            GrabAction.ResizeTopLeft or GrabAction.ResizeBottomRight => PInvoke.IDC_SIZENWSE,
            GrabAction.ResizeTopRight or GrabAction.ResizeBottomLeft => PInvoke.IDC_SIZENESW,
            _ => PInvoke.IDC_SIZEALL,
        };

        // The HCURSOR overloads, not the SafeHandle ones: these are shared system
        // cursors and a safe handle would destroy one on collection.
        PInvoke.SetCursor(PInvoke.LoadCursor(HINSTANCE.Null, shape));
    }

    private static bool TryGetCursor(out PointD cursor)
    {
        if (PInvoke.GetCursorPos(out var point))
        {
            cursor = new PointD(point.X, point.Y);
            return true;
        }

        cursor = default;
        return false;
    }

    /// <summary>
    /// The whole virtual desktop in device pixels, not the frame's current monitor:
    /// clamping to one monitor would make it impossible to drag the frame onto a
    /// second one.
    /// </summary>
    private static RectD VirtualScreen() =>
        new(
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN),
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN),
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN),
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));

    private readonly record struct Drag(GrabAction Action, PointD StartCursor, RectD StartFrame);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _frame.Messages = null;
        _frame.GeometryChanged -= OnGeometryChanged;
        _poller.Sampled -= OnSampled;
        _poller.Dispose();
    }
}

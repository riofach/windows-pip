using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WindowPip.Mirror;

/// <summary>
/// The floating frame the mirror is composited into. A bare Win32 window: it never
/// paints its own client area, because the render path owns those pixels (KTD1).
/// </summary>
/// <remarks>
/// A popup with no caption and no sizing border, so no minimum tracking size ever
/// applies and the frame can shrink to corner size (R6, KTD9). It therefore never
/// receives WM_GETMINMAXINFO, and deliberately has no handler for it -- one would
/// be unreachable code.
/// <para>
/// Move and resize are driven by the app rather than the system sizing loop, so
/// this class exposes them as methods for the interaction controller to call.
/// </para>
/// </remarks>
internal sealed class FrameWindow : IDisposable
{
    // Styles, spelled out because the whole point of this window is its style set.
    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsVisible = 0x10000000;

    private const int WsExTopmost = 0x00000008;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExLayered = 0x00080000;
    private const int WsExNoActivate = 0x08000000;

    private const int GwlExStyle = -20;

    private const uint WmDpiChanged = 0x02E0;

    /// <summary>HWND_TOPMOST. CsWin32 does not surface the pseudo-handles as constants.</summary>
    private static HWND HwndTopmost => new(-1);

    private readonly HwndSource _source;
    private bool _disposed;

    /// <summary>
    /// Handles a raw window message. Returns true when the message was consumed and
    /// the default handling should be skipped.
    /// </summary>
    internal delegate bool MessageHandler(uint message, nint wParam, nint lParam);

    public FrameWindow()
    {
        _source = new HwndSource(new HwndSourceParameters("WindowPip.Frame")
        {
            WindowStyle = WsPopup,
            ExtendedWindowStyle = WsExTopmost | WsExToolWindow | WsExNoActivate,
            PositionX = 0,
            PositionY = 0,
            Width = 320,
            Height = 180,
            UsesPerPixelOpacity = false,
        });

        // WS_EX_LAYERED is deliberately absent, against the plan's stated style set.
        //
        // Two things were established by reading the live window's ex-style rather
        // than reasoning about it. First, HwndSource does not keep the bit: it is
        // gone whether passed in the creation parameters or forced afterwards with
        // SetWindowLongPtr, because WPF resets the extended style when it initialises
        // its render target. Second, nothing in v1 needs it -- click-through comes
        // from WS_EX_TRANSPARENT, which does not require layering, and the compositor
        // renders the mirror without it. Layering is only needed for whole-window
        // opacity, which no requirement asks for.
        //
        // The consequence is that SetLayeredWindowAttributes must not be called here:
        // with the bit absent it fails silently, and its presence in the code would
        // imply a style that is not actually set. If opacity is ever wanted, the bit
        // has to be re-established after WPF finishes initialising, not at creation.

        // No RootVisual: WPF must not own these pixels (KTD2).
        _source.RootVisual = null;

        _source.AddHook(OnMessage);
    }

    public IntPtr Handle => _source.Handle;

    /// <summary>
    /// Set by the interaction controller, and by nothing else. The frame stays dumb:
    /// it forwards messages and does not interpret them.
    /// </summary>
    /// <remarks>
    /// This exists because the frame is the only thing that *can* see these messages.
    /// While it is click-through it receives none at all, which is the whole reason
    /// hover is polled from outside (KTD4); but once the grab modifier drops
    /// WS_EX_TRANSPARENT the window starts receiving real pointer input, and a drag
    /// driven from that is smooth where one driven from the 100 ms poll would run at
    /// ten frames a second.
    /// </remarks>
    internal MessageHandler? Messages { get; set; }

    /// <summary>Current placement in device pixels.</summary>
    public RectD Bounds { get; private set; } = new(0, 0, 320, 180);

    /// <summary>
    /// Raised after any move or resize. The frame notifies rather than reaching out:
    /// it does not know the overlay or the mirror exist.
    /// </summary>
    public event Action<RectD>? GeometryChanged;

    /// <summary>Device pixels per logical unit for the display the frame is on.</summary>
    public double DpiScale =>
        _source.CompositionTarget?.TransformToDevice.M11 is { } m && m > 0 ? m : 1.0;

    public void SetBounds(RectD bounds)
    {
        Bounds = bounds;

        PInvoke.SetWindowPos(
            (HWND)_source.Handle,
            HwndTopmost,
            (int)Math.Round(bounds.X),
            (int)Math.Round(bounds.Y),
            (int)Math.Round(bounds.Width),
            (int)Math.Round(bounds.Height),
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        GeometryChanged?.Invoke(bounds);
    }

    public void Show() => SetVisible(true);

    public void Hide() => SetVisible(false);

    /// <summary>
    /// Turns pointer pass-through on or off. Only the interaction controller calls
    /// this -- nothing else touches the frame's style bits (KTD4).
    /// </summary>
    public void SetInputTransparent(bool transparent)
    {
        var hwnd = (HWND)_source.Handle;

        // GetWindowLongPtr/SetWindowLongPtr only exist in an architecture-committed
        // build, which is why the project pins PlatformTarget to x64 (KTD3).
        var style = PInvoke.GetWindowLongPtr(hwnd, (WINDOW_LONG_PTR_INDEX)GwlExStyle);

        var updated = transparent ? style | WsExTransparent : style & ~WsExTransparent;
        if (updated == style)
        {
            return;
        }

        PInvoke.SetWindowLongPtr(hwnd, (WINDOW_LONG_PTR_INDEX)GwlExStyle, updated);

        // Not optional, and not defensive. SetWindowLongPtr's own documentation says
        // "certain window data is cached, so changes you make using SetWindowLongPtr
        // will not take effect until you call the SetWindowPos function". This is the
        // one style change the whole click-through requirement rests on (R8), so it
        // does not get to depend on whether the cache happened to be cold.
        PInvoke.SetWindowPos(
            hwnd,
            HWND.Null,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE
            | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOZORDER
            | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    /// <summary>
    /// Routes pointer input to the frame until <see cref="ReleaseMouse"/>, so a drag
    /// that travels off the frame keeps arriving. Without it, moving faster than the
    /// window can follow drops the drag the moment the pointer outruns the frame.
    /// </summary>
    public void CaptureMouse() => PInvoke.SetCapture((HWND)_source.Handle);

    public static void ReleaseMouse() => PInvoke.ReleaseCapture();

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        // The frame answers to the system about its own geometry; the interaction
        // controller only ever hears about pointer input.
        if (message == WmDpiChanged && lParam != 0)
        {
            OnDpiChanged(lParam);
            handled = true;
            return 0;
        }

        if (Messages is not { } handler || !handler((uint)message, wParam, lParam))
        {
            return 0;
        }

        handled = true;

        // TRUE, not zero. WM_SETCURSOR reads the result as "stop processing here",
        // and it is the one handled message whose return value carries meaning; the
        // button and move messages ignore it either way.
        return 1;
    }

    /// <summary>
    /// Takes the rectangle the system suggests when the frame crosses onto a display
    /// with a different scale factor (R17).
    /// </summary>
    /// <remarks>
    /// The suggested rectangle is already the frame's current size scaled by the ratio
    /// between the two displays, which is exactly the "same physical size" rule, and it
    /// scales both axes equally so the aspect lock survives untouched. Computing it
    /// here instead would be re-deriving what the system has already worked out, and
    /// getting it subtly wrong at fractional scale factors.
    /// </remarks>
    private void OnDpiChanged(nint lParam)
    {
        var suggested = Marshal.PtrToStructure<RECT>(lParam);

        SetBounds(new RectD(
            suggested.left,
            suggested.top,
            suggested.right - suggested.left,
            suggested.bottom - suggested.top));
    }

    private void SetVisible(bool visible)
    {
        PInvoke.SetWindowPos(
            (HWND)_source.Handle,
            HwndTopmost,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE
            | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            | (visible ? SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW : SET_WINDOW_POS_FLAGS.SWP_HIDEWINDOW));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _source.Dispose();
    }
}

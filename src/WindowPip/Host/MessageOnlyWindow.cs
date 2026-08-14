using System.Windows.Interop;

namespace WindowPip.Host;

/// <summary>
/// A window that exists only to receive messages. The app has no main window
/// (R13), but WM_HOTKEY is delivered to a window, so something has to own a HWND.
/// </summary>
/// <remarks>
/// Built on <see cref="HwndSource"/> rather than a registered window class: it is
/// the documented WPF path, it puts the message loop on the UI dispatcher thread
/// for free, and it keeps the KTD4 invariant that all window mutation happens on
/// the UI thread without any extra marshalling.
/// </remarks>
public sealed class MessageOnlyWindow : IDisposable
{
    private const int HwndMessage = -3;

    private readonly HwndSource _source;
    private bool _disposed;

    public MessageOnlyWindow()
    {
        _source = new HwndSource(new HwndSourceParameters("WindowPip.MessageOnly")
        {
            ParentWindow = new IntPtr(HwndMessage),
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
        });

        _source.AddHook(OnMessage);
    }

    public IntPtr Handle => _source.Handle;

    /// <summary>
    /// Raised for every message. Handlers set <c>Handled</c> when they consume one.
    /// </summary>
    public event Action<WindowMessage>? MessageReceived;

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        var message = new WindowMessage(msg, wParam, lParam);
        MessageReceived?.Invoke(message);
        handled = message.Handled;
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _source.RemoveHook(OnMessage);
        _source.Dispose();
    }
}

/// <summary>Mutable so a handler can mark a message consumed.</summary>
public sealed class WindowMessage(int id, IntPtr wParam, IntPtr lParam)
{
    public int Id { get; } = id;
    public IntPtr WParam { get; } = wParam;
    public IntPtr LParam { get; } = lParam;
    public bool Handled { get; set; }
}

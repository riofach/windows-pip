using Windows.Win32;
using Windows.Win32.Foundation;

namespace WindowPip.Host;

/// <summary>
/// Registers global hotkeys against a message-only window and routes WM_HOTKEY
/// back to named actions. Hotkeys fire regardless of which app has focus (R13).
/// </summary>
internal sealed class HotkeyRegistrar : IDisposable
{
    private const int WmHotkey = 0x0312;

    private readonly HWND _hwnd;
    private readonly Dictionary<int, Action> _handlers = [];
    private readonly List<string> _failures = [];
    private int _nextId = 1;
    private bool _disposed;

    public HotkeyRegistrar(IntPtr hwnd) => _hwnd = (HWND)hwnd;

    /// <summary>
    /// Combinations that another application already owns. Surfaced to the user
    /// rather than failing silently -- a hotkey that does nothing with no
    /// explanation is indistinguishable from a broken app.
    /// </summary>
    public IReadOnlyList<string> Failures => _failures;

    public bool Register(HotkeySpec spec, Action handler)
    {
        var id = _nextId++;

        if (!PInvoke.RegisterHotKey(_hwnd, id, spec.Modifiers, spec.VirtualKey))
        {
            _failures.Add(spec.Text);
            return false;
        }

        _handlers[id] = handler;
        return true;
    }

    /// <summary>Dispatches a message; returns true when it was a hotkey we own.</summary>
    public bool TryHandle(WindowMessage message)
    {
        if (message.Id != WmHotkey)
        {
            return false;
        }

        if (!_handlers.TryGetValue((int)message.WParam, out var handler))
        {
            return false;
        }

        message.Handled = true;
        handler();
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        foreach (var id in _handlers.Keys)
        {
            PInvoke.UnregisterHotKey(_hwnd, id);
        }

        _handlers.Clear();
    }
}

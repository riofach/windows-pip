using System.Windows.Threading;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace WindowPip.Mirror;

/// <summary>
/// Watches the source window on its own slow tick and reports state transitions.
/// </summary>
/// <remarks>
/// Deliberately separate from cursor sampling. Source liveness is a 2 Hz concern
/// and hover responsiveness is a 30 Hz one; sharing a timer would force the fast
/// rate onto both and burn CPU for nothing.
/// <para>
/// Emits only on transition, so the controller never re-registers a thumbnail on a
/// tick where nothing changed.
/// </para>
/// </remarks>
internal sealed unsafe class SourceWatcher : IDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(500);

    private readonly DispatcherTimer _timer;
    private HWND _source;
    private MirrorState _lastState = MirrorState.Idle;
    private SizeD _lastSize;
    private bool _disposed;

    public SourceWatcher()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TickInterval };
        _timer.Tick += (_, _) => Poll();
    }

    public event Action<MirrorState>? StateChanged;

    /// <summary>Raised when the source changes shape while mirrored (KTD11).</summary>
    public event Action<SizeD>? SourceReshaped;

    public void Watch(IntPtr source)
    {
        _source = (HWND)source;
        _lastState = MirrorState.Idle;
        _lastSize = default;
        _timer.Start();
        Poll();
    }

    public void Stop()
    {
        _timer.Stop();
        _source = default;
        _lastState = MirrorState.Idle;
        _lastSize = default;
    }

    public static SourceProbe Probe(IntPtr handle)
    {
        var hwnd = (HWND)handle;

        if (hwnd.IsNull || !PInvoke.IsWindow(hwnd))
        {
            return new SourceProbe(IsWindow: false, IsVisible: false, IsIconic: false, IsCloaked: false, Size: default);
        }

        var size = default(SizeD);
        if (PInvoke.GetWindowRect(hwnd, out var rect))
        {
            size = new SizeD(rect.right - rect.left, rect.bottom - rect.top);
        }

        return new SourceProbe(
            IsWindow: true,
            IsVisible: PInvoke.IsWindowVisible(hwnd),
            IsIconic: PInvoke.IsIconic(hwnd),
            IsCloaked: CloakValue(handle) != 0,
            Size: size);
    }

    /// <summary>
    /// A nonzero cloak value means the window is alive but not being composited --
    /// a suspended store app, or one sitting on another virtual desktop. Shared with
    /// the picker's enumerator, which needs the same question answered the same way.
    /// </summary>
    internal static uint CloakValue(IntPtr handle)
    {
        uint cloaked = 0;
        var hr = PInvoke.DwmGetWindowAttribute(
            (HWND)handle,
            DWMWINDOWATTRIBUTE.DWMWA_CLOAKED,
            &cloaked,
            sizeof(uint));

        // The call fails on some windows; treating those as not cloaked matches
        // Microsoft's own capture sample.
        return hr.Succeeded ? cloaked : 0;
    }

    private void Poll()
    {
        if (_source.IsNull)
        {
            return;
        }

        var probe = Probe(_source);
        var state = SourceState.Classify(probe);

        if (state != _lastState)
        {
            _lastState = state;
            StateChanged?.Invoke(state);
        }

        if (state == MirrorState.Live && SourceState.AspectRatioChanged(_lastSize, probe.Size))
        {
            _lastSize = probe.Size;
            SourceReshaped?.Invoke(probe.Size);
        }
        else if (_lastSize.IsEmpty)
        {
            _lastSize = probe.Size;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
    }
}

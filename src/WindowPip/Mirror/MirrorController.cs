using WindowPip.Config;

namespace WindowPip.Mirror;

/// <summary>
/// Owns the mirror: what is attached, where the frame is, and what the tray says.
/// Exactly one source at a time (R4).
/// </summary>
internal sealed class MirrorController : IDisposable
{
    private readonly FrameWindow _frame;
    private readonly ThumbnailMirror _mirror = new();
    private readonly SourceWatcher _watcher = new();
    private readonly AppConfig _config;

    private IntPtr _source;
    private string? _sourceTitle;
    private MirrorState _state = MirrorState.Idle;
    private bool _disposed;

    public MirrorController(FrameWindow frame, AppConfig config)
    {
        _frame = frame;
        _config = config;

        // The frame only announces; the controller is what reacts. Without this the
        // mirror would keep its attach-time rectangle and the image would detach
        // from the frame the first time the user resized it.
        _frame.GeometryChanged += OnFrameGeometryChanged;

        _watcher.StateChanged += OnSourceStateChanged;
        _watcher.SourceReshaped += OnSourceReshaped;
    }

    public MirrorState State => _state;

    public bool IsAttached => _mirror.IsAttached;

    /// <summary>Raised whenever the tray tooltip should change (R14).</summary>
    public event Action<string>? StatusChanged;

    /// <summary>
    /// Raised when a mirror goes live, carrying the source's title. The interaction
    /// layer starts sampling on this and stops on <see cref="Detached"/>, so with
    /// nothing mirrored the app runs no timers at all.
    /// </summary>
    public event Action<string?>? Attached;

    public event Action? Detached;

    /// <summary>The source's shape, which aspect-locked resizing needs (KTD11).</summary>
    public SizeD SourceSize => _mirror.SourceSize;

    /// <summary>What is mirrored now, so the picker can mark it in the list.</summary>
    public IntPtr CurrentSource => _source;

    /// <summary>
    /// Attaches a new source, replacing any current one. Returns false when the
    /// window went away between being listed and being chosen.
    /// </summary>
    public bool Attach(IntPtr source, string? title)
    {
        Detach();

        if (!_mirror.Attach(_frame.Handle, source))
        {
            SetState(MirrorState.Idle, title: null);
            return false;
        }

        _source = source;
        _sourceTitle = title;

        // KTD11: keep position and width, take height from the new source's shape.
        var reshaped = FrameGeometry.ReshapeForSource(
            _frame.Bounds,
            _mirror.SourceSize,
            _config.MinFrameWidth * _frame.DpiScale);

        _frame.SetBounds(reshaped);
        _frame.Show();

        _watcher.Watch(source);
        SetState(MirrorState.Live, title);
        Attached?.Invoke(title);

        return true;
    }

    /// <summary>Tears the mirror down and returns the app to tray-only (R12, F4).</summary>
    public void Detach()
    {
        if (!_mirror.IsAttached && _state == MirrorState.Idle)
        {
            return;
        }

        _watcher.Stop();
        _mirror.Detach();
        _frame.Hide();

        _source = IntPtr.Zero;
        _sourceTitle = null;
        SetState(MirrorState.Idle, title: null);
        Detached?.Invoke();
    }

    private void OnFrameGeometryChanged(RectD bounds)
    {
        // The destination is in the frame's client space, and a borderless popup's
        // client area is the whole window.
        _mirror.SetDestination(new RectD(0, 0, bounds.Width, bounds.Height));
    }

    private void OnSourceStateChanged(MirrorState state)
    {
        if (state == MirrorState.Gone)
        {
            Detach();
            return;
        }

        SetState(state, _sourceTitle);
    }

    private void OnSourceReshaped(SizeD _)
    {
        var size = _mirror.RefreshSourceSize();

        _frame.SetBounds(FrameGeometry.ReshapeForSource(
            _frame.Bounds,
            size,
            _config.MinFrameWidth * _frame.DpiScale));
    }

    private void SetState(MirrorState state, string? title)
    {
        _state = state;
        StatusChanged?.Invoke(TrayStatusText.For(title, state));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _frame.GeometryChanged -= OnFrameGeometryChanged;
        _watcher.Dispose();
        _mirror.Dispose();
    }
}

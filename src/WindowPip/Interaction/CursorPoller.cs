using System.Windows.Threading;
using Windows.Win32;
using WindowPip.Mirror;

namespace WindowPip.Interaction;

/// <summary>
/// Samples the cursor and reports what it saw. Emits only -- it holds no state
/// machine, decides nothing, and touches no window.
/// </summary>
/// <remarks>
/// A click-through window receives no pointer messages at all, so hover has to be
/// observed from outside it. KTD4 rejects the two event-driven ways of doing that: a
/// low-level mouse hook can exceed the system timeout and be removed silently with no
/// way for the app to notice, and raw input trades idle cost for a callback on every
/// mouse movement across the whole desktop. A win-event hook on the cursor was
/// considered here too and falls to the same objection as raw input -- out-of-context
/// events are queued rather than synchronous, so it avoids the hook hazard, but it
/// still fires desktop-wide on every movement.
/// <para>
/// So: polling, in two tiers. The plan calls the far tier "no timer at all", which
/// cannot be built -- with nothing running, nothing would ever notice the pointer
/// *arriving*. The far tier is a slow tick instead, and the honest cost is four
/// <c>GetCursorPos</c> calls a second, which is far below anything a CPU meter can
/// display. Truly zero timers is reachable only with no mirror attached, and that is
/// what <see cref="Stop"/> is for.
/// </para>
/// </remarks>
internal sealed class CursorPoller : IDisposable
{
    /// <summary>Tick while the pointer is on or near the frame.</summary>
    private static readonly TimeSpan NearInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Tick while the pointer is away. Cheap enough to be unmeasurable.</summary>
    private static readonly TimeSpan FarInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How far outside the frame still counts as near, in device pixels. Wide enough
    /// that the fast tier is already running by the time the pointer arrives, so the
    /// frame does not feel like it responds late.
    /// </summary>
    public const double NearMargin = 64;

    private const int KeyDownMask = 0x8000;
    private const ushort VkLeftButton = 0x01;
    private const ushort VkRightButton = 0x02;

    private readonly DispatcherTimer _timer;

    private GrabModifier _modifier;
    private RectD _frame;
    private bool _disposed;

    public CursorPoller()
    {
        // Background priority so sampling yields to rendering and input. The tick is
        // coalescable by nature: a missed one costs at most 100 ms of hover latency,
        // never correctness, because every sample is a full reading of current
        // conditions rather than a change to be applied in order (KTD10).
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = FarInterval };
        _timer.Tick += (_, _) => Sample();
    }

    public event Action<CursorSample>? Sampled;

    public bool IsRunning => _timer.IsEnabled;

    /// <summary>Starts sampling. Called when a mirror attaches, not at startup.</summary>
    public void Start(GrabModifier modifier, RectD frame)
    {
        _modifier = modifier;
        _frame = frame;
        _timer.Interval = FarInterval;
        _timer.Start();
        Sample();
    }

    public void Stop() => _timer.Stop();

    /// <summary>
    /// Keeps the poller's idea of the frame current, so the tier decision follows the
    /// frame as it is moved and resized.
    /// </summary>
    public void SetFrame(RectD frame) => _frame = frame;

    private void Sample()
    {
        if (!PInvoke.GetCursorPos(out var point))
        {
            return;
        }

        var position = new PointD(point.X, point.Y);

        var sample = new CursorSample(
            position,
            ModifierDown: IsDown(_modifier.Primary) || IsDown(_modifier.Secondary),

            // Physical buttons, not logical ones: GetAsyncKeyState reports VK_LBUTTON
            // as the left-hand button even for a user who has swapped them. The
            // interaction controller does not trust these for an in-progress drag --
            // it started that drag from a real button message and knows better.
            LeftButtonDown: IsDown(VkLeftButton),
            RightButtonDown: IsDown(VkRightButton));

        _timer.Interval = _frame.Inflate(NearMargin).Contains(position) ? NearInterval : FarInterval;

        Sampled?.Invoke(sample);
    }

    private static bool IsDown(ushort virtualKey) =>
        virtualKey != 0 && (PInvoke.GetAsyncKeyState(virtualKey) & KeyDownMask) != 0;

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

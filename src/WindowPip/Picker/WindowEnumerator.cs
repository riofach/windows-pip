using System.IO;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;
using WindowPip.Mirror;

namespace WindowPip.Picker;

/// <summary>
/// Walks the desktop's top-level windows and probes each one, producing the plain
/// records <see cref="WindowListFilter"/> reasons over. Every Win32 call the picker
/// makes lives here.
/// </summary>
/// <remarks>
/// It returns <b>every</b> top-level window, including invisible ones, and that is
/// deliberate: the filter's owner walk follows last-active-popup through windows that
/// are themselves hidden, so pre-filtering by visibility here would hide the very
/// links the walk needs and make owned dialogs disappear.
/// <para>
/// The expensive probes -- cloak state, display affinity, executable name -- run only
/// for windows that could plausibly be shown. The picker is summoned by hotkey, so its
/// latency is felt directly, and a desktop can carry a few hundred top-level windows
/// of which a dozen are real.
/// </para>
/// </remarks>
internal static unsafe class WindowEnumerator
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExAppWindow = 0x00040000;

    public static IReadOnlyList<WindowRecord> Enumerate()
    {
        var records = new List<WindowRecord>();

        // Executable name is a per-process fact and windows come in clusters per
        // process, so it is resolved once rather than once per window.
        var executables = new Dictionary<uint, string>();

        PInvoke.EnumWindows(
            (hwnd, _) =>
            {
                records.Add(Probe(hwnd, executables));
                return true;
            },
            default);

        return records;
    }

    private static WindowRecord Probe(HWND hwnd, Dictionary<uint, string> executables)
    {
        var visible = (bool)PInvoke.IsWindowVisible(hwnd);
        var title = GetTitle(hwnd);

        // Cheap fields only, for a window that cannot be shown. It still has to carry
        // its owner links so the walk can pass through it.
        if (!visible || title.Length == 0)
        {
            return new WindowRecord(
                Handle: hwnd,
                Title: title,
                Executable: string.Empty,
                RootAncestor: PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOT),
                RootOwner: PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOTOWNER),
                Owner: PInvoke.GetWindow(hwnd, GET_WINDOW_CMD.GW_OWNER),
                LastActivePopup: PInvoke.GetLastActivePopup(hwnd),
                IsVisible: false,
                IsIconic: false,
                CloakValue: 0,
                IsToolWindow: false,
                IsAppWindow: false,
                ExcludedFromCapture: false,
                Bounds: default);
        }

        var exStyle = (long)PInvoke.GetWindowLongPtr(hwnd, (WINDOW_LONG_PTR_INDEX)GwlExStyle);

        var bounds = default(RectD);
        if (PInvoke.GetWindowRect(hwnd, out var rect))
        {
            bounds = new RectD(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
        }

        return new WindowRecord(
            Handle: hwnd,
            Title: title,
            Executable: ExecutableFor(hwnd, executables),
            RootAncestor: PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOT),
            RootOwner: PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOTOWNER),
            Owner: PInvoke.GetWindow(hwnd, GET_WINDOW_CMD.GW_OWNER),
            LastActivePopup: PInvoke.GetLastActivePopup(hwnd),
            IsVisible: true,
            IsIconic: PInvoke.IsIconic(hwnd),
            CloakValue: SourceWatcher.CloakValue(hwnd),
            IsToolWindow: (exStyle & WsExToolWindow) != 0,
            IsAppWindow: (exStyle & WsExAppWindow) != 0,
            ExcludedFromCapture: IsExcludedFromCapture(hwnd),
            Bounds: bounds);
    }

    private static string GetTitle(HWND hwnd)
    {
        var length = PInvoke.GetWindowTextLength(hwnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        Span<char> buffer = length < 256 ? stackalloc char[length + 1] : new char[length + 1];

        var copied = PInvoke.GetWindowText(hwnd, buffer);

        return copied > 0 ? new string(buffer[..copied]) : string.Empty;
    }

    /// <summary>
    /// A window that has opted out of capture registers a thumbnail successfully and
    /// then renders blank. Anything other than WDA_NONE means that (KTD6, R11).
    /// </summary>
    private static bool IsExcludedFromCapture(HWND hwnd) =>
        PInvoke.GetWindowDisplayAffinity(hwnd, out var affinity)
        && affinity != (uint)WINDOW_DISPLAY_AFFINITY.WDA_NONE;

    private static string ExecutableFor(HWND hwnd, Dictionary<uint, string> cache)
    {
        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(hwnd, &pid);

        if (pid == 0)
        {
            return string.Empty;
        }

        if (cache.TryGetValue(pid, out var cached))
        {
            return cached;
        }

        var name = QueryExecutable(pid);
        cache[pid] = name;

        return name;
    }

    private static string QueryExecutable(uint pid)
    {
        // LIMITED_INFORMATION rather than QUERY_INFORMATION: it is the right the
        // documentation recommends for exactly this, and it succeeds against elevated
        // and protected processes where the wider right is refused.
        using var process = PInvoke.OpenProcess_SafeHandle(
            PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION,
            false,
            pid);

        if (process.IsInvalid)
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[260];
        var size = (uint)buffer.Length;

        if (!PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, ref size))
        {
            return string.Empty;
        }

        var full = new string(buffer[..(int)size]);

        // Only the file name: the full path is noise in a list the user scans, and the
        // filter matches on what they would type.
        return Path.GetFileName(full);
    }
}

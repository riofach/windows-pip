using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace WindowPip.Mirror;

/// <summary>
/// A display's usable area and its scale factor, travelling together because restoring
/// a frame needs both and reading them from different places is how they get out of
/// step on a mixed-DPI desktop.
/// </summary>
internal readonly record struct DisplayInfo(RectD WorkArea, double Scale);

/// <summary>
/// Names a display by something the hardware owns, and finds it again later (KTD7).
/// </summary>
/// <remarks>
/// The obvious identifiers are both wrong. A GDI device name like <c>\\.\DISPLAY1</c>
/// and a screen index are positions in an enumeration: they are handed out in
/// attachment order and reshuffle on dock, undock and replug, which is the exact
/// event R17 exists to survive. Saving either would mean the frame reliably came back
/// on the wrong monitor precisely when the user had changed monitors.
/// <para>
/// What is stable is the monitor's device path, which the display-config API derives
/// from the hardware itself. Getting it costs a walk: the window gives a monitor, the
/// monitor gives a GDI device name, and that name has to be matched against the source
/// half of each active display-config path before the target half can be asked for its
/// device path. The GDI name is used only as the join key inside a single query, never
/// stored.
/// </para>
/// </remarks>
internal static unsafe class DisplayIdentity
{
    /// <summary>The stable identity of the display holding <paramref name="window"/>, or null.</summary>
    public static string? ForWindow(IntPtr window)
    {
        var gdiName = GdiDeviceNameFor(window);

        return gdiName is null ? null : DevicePathFor(gdiName);
    }

    /// <summary>
    /// The display with this identity, or null when it is no longer attached.
    /// </summary>
    /// <remarks>
    /// Work area rather than full bounds, so a restored frame does not land underneath
    /// the taskbar. The scale factor comes with it because restoring needs the scale of
    /// the display being restored *to*, which is not necessarily the one the frame
    /// happens to be sitting on when the app starts.
    /// </remarks>
    public static DisplayInfo? Find(string? displayId)
    {
        if (string.IsNullOrEmpty(displayId))
        {
            return null;
        }

        var gdiName = GdiDeviceNameForPath(displayId);
        if (gdiName is null)
        {
            return null;
        }

        DisplayInfo? found = null;

        EnumerateMonitors((monitor, info) =>
        {
            if (!DeviceNameOf(info).Equals(gdiName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            found = new DisplayInfo(ToRect(info.monitorInfo.rcWork), ScaleOf(monitor));
            return false;
        });

        return found;
    }

    /// <summary>The primary display: where a frame goes when the one it was left on is gone.</summary>
    public static DisplayInfo Primary()
    {
        DisplayInfo? primary = null;

        EnumerateMonitors((monitor, info) =>
        {
            // MONITORINFOF_PRIMARY.
            if ((info.monitorInfo.dwFlags & 1) == 0)
            {
                return true;
            }

            primary = new DisplayInfo(ToRect(info.monitorInfo.rcWork), ScaleOf(monitor));
            return false;
        });

        // A machine with no primary display is not a state this app can be running in,
        // but a zero rectangle would silently collapse the frame, so pick something.
        return primary ?? new DisplayInfo(new RectD(0, 0, 1920, 1080), 1.0);
    }

    /// <summary>
    /// Device pixels per logical unit for a monitor, read from the monitor rather than
    /// from the frame.
    /// </summary>
    /// <remarks>
    /// EFFECTIVE_DPI is the one that tracks the user's scaling choice; the angular and
    /// raw variants describe the panel, not how Windows is drawing on it.
    /// </remarks>
    private static double ScaleOf(HMONITOR monitor) =>
        PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded
        && dpiX > 0
            ? dpiX / 96.0
            : 1.0;

    private static string? GdiDeviceNameFor(IntPtr window)
    {
        var monitor = PInvoke.MonitorFromWindow((HWND)window, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (monitor.IsNull)
        {
            return null;
        }

        var info = new MONITORINFOEXW { monitorInfo = { cbSize = (uint)sizeof(MONITORINFOEXW) } };

        return PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info) ? DeviceNameOf(info) : null;
    }

    /// <summary>Walks the active display-config paths, handing each source name and target path to the visitor.</summary>
    private static bool TryWalkPaths(Func<string, DISPLAYCONFIG_PATH_INFO, bool> visit)
    {
        if (PInvoke.GetDisplayConfigBufferSizes(
                QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS,
                out var pathCount,
                out var modeCount) != WIN32_ERROR.NO_ERROR)
        {
            return false;
        }

        var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];

        if (PInvoke.QueryDisplayConfig(
                QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS,
                ref pathCount,
                paths,
                ref modeCount,
                modes) != WIN32_ERROR.NO_ERROR)
        {
            return false;
        }

        for (var i = 0; i < pathCount; i++)
        {
            var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
            {
                header =
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                    size = (uint)sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME),
                    adapterId = paths[i].sourceInfo.adapterId,
                    id = paths[i].sourceInfo.id,
                },
            };

            if (PInvoke.DisplayConfigGetDeviceInfo(ref source.header) != 0)
            {
                continue;
            }

            if (!visit(Trim(source.viewGdiDeviceName.AsReadOnlySpan()), paths[i]))
            {
                return true;
            }
        }

        return true;
    }

    private static string? DevicePathFor(string gdiName)
    {
        string? result = null;

        TryWalkPaths((source, path) =>
        {
            if (!source.Equals(gdiName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            result = TargetDevicePath(path);
            return false;
        });

        return result;
    }

    private static string? GdiDeviceNameForPath(string displayId)
    {
        string? result = null;

        TryWalkPaths((source, path) =>
        {
            if (!string.Equals(TargetDevicePath(path), displayId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            result = source;
            return false;
        });

        return result;
    }

    private static string? TargetDevicePath(DISPLAYCONFIG_PATH_INFO path)
    {
        var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            header =
            {
                type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                size = (uint)sizeof(DISPLAYCONFIG_TARGET_DEVICE_NAME),
                adapterId = path.targetInfo.adapterId,
                id = path.targetInfo.id,
            },
        };

        if (PInvoke.DisplayConfigGetDeviceInfo(ref target.header) != 0)
        {
            return null;
        }

        var devicePath = Trim(target.monitorDevicePath.AsReadOnlySpan());

        return devicePath.Length == 0 ? null : devicePath;
    }

    private static void EnumerateMonitors(Func<HMONITOR, MONITORINFOEXW, bool> visit)
    {
        PInvoke.EnumDisplayMonitors(
            default,
            (RECT?)null,
            (HMONITOR monitor, HDC _, RECT* _, LPARAM _) =>
            {
                var info = new MONITORINFOEXW { monitorInfo = { cbSize = (uint)sizeof(MONITORINFOEXW) } };

                return !PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info) || visit(monitor, info);
            },
            default);
    }

    private static string DeviceNameOf(MONITORINFOEXW info) => Trim(info.szDevice.AsReadOnlySpan());

    private static string Trim(ReadOnlySpan<char> value)
    {
        var end = value.IndexOf('\0');

        return (end < 0 ? value : value[..end]).ToString();
    }

    private static RectD ToRect(RECT rect) =>
        new(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
}

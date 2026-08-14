using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WindowPip.Host;

/// <summary>
/// The app's only persistent surface (R13). Built directly on the shell
/// notification API rather than a tray package (KTD8).
/// </summary>
internal sealed unsafe class TrayHost : IDisposable
{
    /// <summary>
    /// szTip is a fixed 128-character buffer including its null terminator, so a
    /// long window title has to be truncated rather than assigned (KTD8).
    /// </summary>
    public const int MaxTooltipLength = 127;

    private const int IdiApplication = 32512;
    private const uint TrayIconId = 1;

    private readonly HWND _hwnd;
    private HICON _icon;
    private bool _added;
    private bool _disposed;

    public TrayHost(IntPtr hwnd)
    {
        _hwnd = (HWND)hwnd;
        _icon = PInvoke.LoadIcon(HINSTANCE.Null, (PCWSTR)(char*)(nint)IdiApplication);
    }

    public void Show(string tooltip)
    {
        var data = BuildData(tooltip);
        _added = PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, in data);
    }

    /// <summary>Reports the current source and mirror state (R14).</summary>
    public void SetTooltip(string tooltip)
    {
        if (!_added)
        {
            return;
        }

        var data = BuildData(tooltip);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in data);
    }

    /// <summary>Truncates to what szTip can hold. Public so it can be tested directly.</summary>
    public static string Truncate(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return text.Length <= MaxTooltipLength ? text : text[..MaxTooltipLength];
    }

    private NOTIFYICONDATAW BuildData(string tooltip)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = TrayIconId,
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP,
            hIcon = _icon,
        };

        var span = data.szTip.AsSpan();
        span.Clear();
        Truncate(tooltip).CopyTo(span);

        return data;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_added)
        {
            var data = new NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
                hWnd = _hwnd,
                uID = TrayIconId,
            };
            PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in data);
            _added = false;
        }

        if (!_icon.IsNull)
        {
            // A shared stock icon must not be destroyed, so just drop the handle.
            _icon = default;
        }
    }
}

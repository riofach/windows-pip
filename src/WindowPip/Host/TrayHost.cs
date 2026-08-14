using System.Runtime.InteropServices;
using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WindowPip.Host;

/// <summary>
/// The app's only persistent surface (R13), and its only way out. Built directly on
/// the shell notification API rather than a tray package (KTD8).
/// </summary>
/// <remarks>
/// <para>
/// The icon was originally registered against <see cref="MessageOnlyWindow"/> and
/// carried only NIF_ICON and NIF_TIP. Without NIF_MESSAGE the shell posts nothing
/// back, so the icon was inert: neither click did anything, and the app could only be
/// ended from Task Manager. That cost more than the missing menu -- being killed skips
/// <c>Application.OnExit</c>, so saved geometry only ever survived a drag release, and
/// it skips <see cref="Dispose"/>, so NIM_DELETE never ran and the icon lingered as a
/// ghost until something made the shell re-poll it.
/// </para>
/// <para>
/// This class therefore owns its own HWND rather than borrowing the message-only one.
/// A message-only window (HWND_MESSAGE parent) can never become the foreground window,
/// and <c>TrackPopupMenuEx</c> needs a foreground owner or the menu it opens will not
/// close when the user clicks away from it. The window here is an ordinary popup that
/// is simply never shown, which can take the foreground.
/// </para>
/// <para>
/// The menu holds lifecycle commands only. KTD's rejection of a tray menu is about how
/// a source gets chosen -- that stays the keyboard picker -- and says nothing about how
/// the app is closed, which no requirement ever covered.
/// </para>
/// </remarks>
internal sealed unsafe class TrayHost : IDisposable
{
    /// <summary>
    /// szTip is a fixed 128-character buffer including its null terminator, so a
    /// long window title has to be truncated rather than assigned (KTD8).
    /// </summary>
    public const int MaxTooltipLength = 127;

    private const int IdiApplication = 32512;
    private const uint TrayIconId = 1;

    // Styles spelled out, as elsewhere in this app: an invisible popup that exists to
    // own the tray icon and to be a legal foreground owner for the menu. TOOLWINDOW
    // keeps it out of Alt+Tab even though it is never shown.
    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExToolWindow = 0x00000080;

    /// <summary>
    /// WM_APP + 1. Anything at or above WM_APP is reserved for the application, so the
    /// shell can post tray events here without colliding with a system message.
    /// </summary>
    private const int WmTrayCallback = 0x8000 + 1;

    private const uint WmNull = 0x0000;
    private const int WmRButtonUp = 0x0205;
    private const int WmContextMenu = 0x007B;

    // Menu command ids. Nonzero, because TrackPopupMenuEx returns zero for "dismissed
    // without choosing anything" and the two must stay distinguishable.
    private const uint CmdDetach = 1;
    private const uint CmdExit = 2;

    private readonly HwndSource _source;
    private HICON _icon;
    private bool _added;
    private bool _disposed;

    public TrayHost()
    {
        _source = new HwndSource(new HwndSourceParameters("WindowPip.Tray")
        {
            WindowStyle = WsPopup,
            ExtendedWindowStyle = WsExToolWindow,
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
        })
        {
            RootVisual = null,
        };

        _source.AddHook(OnMessage);

        _icon = PInvoke.LoadIcon(HINSTANCE.Null, (PCWSTR)(char*)(nint)IdiApplication);
    }

    /// <summary>Detach the current mirror (R12), same effect as the detach hotkey.</summary>
    public event Action? DetachRequested;

    /// <summary>
    /// Quit. Raised so the app can shut down through WPF rather than having this class
    /// reach for <c>Application.Current</c>, which would make it untestable and would
    /// also skip whatever else the app wants to do on the way out.
    /// </summary>
    public event Action? ExitRequested;

    /// <summary>
    /// Whether there is a mirror to detach. Drives the menu item's grey state, so the
    /// menu never offers an action that would do nothing.
    /// </summary>
    public bool CanDetach { get; set; }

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
            hWnd = (HWND)_source.Handle,
            uID = TrayIconId,

            // NIF_MESSAGE is what makes the icon live rather than decorative: without
            // it uCallbackMessage is ignored and the shell reports no clicks at all.
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_ICON
                | NOTIFY_ICON_DATA_FLAGS.NIF_TIP
                | NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE,
            uCallbackMessage = WmTrayCallback,
            hIcon = _icon,
        };

        var span = data.szTip.AsSpan();
        span.Clear();
        Truncate(tooltip).CopyTo(span);

        return data;
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WmTrayCallback)
        {
            return 0;
        }

        // For the classic (non-NOTIFYICON_VERSION_4) registration the mouse message is
        // in the low word of lParam and the icon id is in wParam.
        var mouseMessage = (int)(lParam & 0xFFFF);

        if (mouseMessage is WmRButtonUp or WmContextMenu)
        {
            ShowMenu();
            handled = true;
        }

        return 0;
    }

    private void ShowMenu()
    {
        if (!PInvoke.GetCursorPos(out var cursor))
        {
            return;
        }

        var window = (HWND)_source.Handle;

        // Required before TrackPopupMenuEx, and it is allowed to succeed here because
        // the user just clicked our icon, which makes this process the one that
        // received the last input event.
        PInvoke.SetForegroundWindow(window);

        var menu = PInvoke.CreatePopupMenu();
        if (menu.IsNull)
        {
            return;
        }

        try
        {
            AppendItem(menu, CanDetach ? MENU_ITEM_FLAGS.MF_STRING : MENU_ITEM_FLAGS.MF_GRAYED, CmdDetach, "Detach mirror");
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default);
            AppendItem(menu, MENU_ITEM_FLAGS.MF_STRING, CmdExit, "Exit WindowPip");

            // TPM_RETURNCMD hands the choice back directly instead of posting
            // WM_COMMAND, which keeps the decision here rather than spreading tray
            // handling across a message switch.
            var chosen = PInvoke.TrackPopupMenuEx(
                menu,
                (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON),
                cursor.X,
                cursor.Y,
                window,
                null);

            switch ((uint)chosen.Value)
            {
                case CmdDetach:
                    DetachRequested?.Invoke();
                    break;

                case CmdExit:
                    ExitRequested?.Invoke();
                    break;
            }
        }
        finally
        {
            PInvoke.DestroyMenu(menu);

            // Long-standing shell quirk: without a message posted to the owner after
            // the menu closes, the first click somewhere else is swallowed dismissing
            // it and the user has to click twice.
            PInvoke.PostMessage(window, WmNull, default, default);
        }
    }

    private static void AppendItem(HMENU menu, MENU_ITEM_FLAGS flags, uint id, string text)
    {
        // .NET strings are null-terminated in memory, so a fixed pointer is already a
        // valid PCWSTR. The friendly AppendMenu overload wants a SafeHandle, which
        // CreatePopupMenu does not hand back.
        fixed (char* p = text)
        {
            PInvoke.AppendMenu(menu, flags, id, new PCWSTR(p));
        }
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
                hWnd = (HWND)_source.Handle,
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

        _source.RemoveHook(OnMessage);
        _source.Dispose();
    }
}

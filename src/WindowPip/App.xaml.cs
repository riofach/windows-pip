using System.Text;
using System.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;
using WindowPip.Config;
using WindowPip.Host;
using WindowPip.Interaction;
using WindowPip.Mirror;
using WindowPip.Overlay;

namespace WindowPip;

public partial class App : Application
{
    private SingleInstanceGuard? _instanceGuard;
    private MessageOnlyWindow? _messageWindow;
    private HotkeyRegistrar? _hotkeys;
    private TrayHost? _tray;
    private FrameWindow? _frame;
    private MirrorController? _mirror;
    private OverlayWindow? _overlay;
    private FrameInteractionController? _interaction;

    internal AppConfig Config { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Before anything registers a hotkey or a tray icon.
        _instanceGuard = SingleInstanceGuard.Acquire();
        if (!_instanceGuard.IsPrimary)
        {
            Shutdown();
            return;
        }

        Config = ConfigStore.Load();

        _messageWindow = new MessageOnlyWindow();
        _messageWindow.MessageReceived += OnMessage;

        _tray = new TrayHost(_messageWindow.Handle);
        _tray.Show(TrayStatusText.For(null, MirrorState.Idle));

        _frame = new FrameWindow();
        _mirror = new MirrorController(_frame, Config);
        _mirror.StatusChanged += text => _tray?.SetTooltip(text);

        // Owned by the frame, so the window manager keeps it above without any
        // topmost juggling (KTD5).
        _overlay = new OverlayWindow(_frame.Handle);
        _interaction = new FrameInteractionController(_frame, _overlay, Config, () => _mirror.SourceSize);

        // Sampling is tied to having something to mirror: idle, the app runs no
        // timers at all.
        _mirror.Attached += title => _interaction.Start(title);
        _mirror.Detached += () => _interaction.Stop();

        _hotkeys = new HotkeyRegistrar(_messageWindow.Handle);
        _hotkeys.Register(HotkeySpec.ParseOrDefault(Config.SummonHotkey, AppConfig.DefaultSummonHotkey), OnSummon);
        _hotkeys.Register(HotkeySpec.ParseOrDefault(Config.DetachHotkey, AppConfig.DefaultDetachHotkey), OnDetach);

        if (_hotkeys.Failures.Count > 0)
        {
            MessageBox.Show(
                $"These hotkeys are already in use by another application:\n\n  {string.Join("\n  ", _hotkeys.Failures)}\n\n" +
                $"Edit {ConfigStore.DefaultPath} to pick different combinations.",
                "WindowPip",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        AttachTemporarySource(e.Args);
    }

    private void OnMessage(WindowMessage message) => _hotkeys?.TryHandle(message);

    /// <summary>U5 replaces this with the picker.</summary>
    private void OnSummon() => AttachTemporarySource(Environment.GetCommandLineArgs()[1..]);

    /// <summary>R12, F4: detach without opening the picker.</summary>
    private void OnDetach() => _mirror?.Detach();

    // ---------------------------------------------------------------------
    // TEMPORARY: source selection until U5's picker lands.
    //
    // Run with:  WindowPip.exe --source "mpv"
    //
    // Delete this method and its call sites in U5, the same way U1's spike is
    // deleted -- it exists only so U4 can be exercised before a picker exists.
    // ---------------------------------------------------------------------
    private void AttachTemporarySource(string[] args)
    {
        var index = Array.IndexOf(args, "--source");
        if (index < 0 || index + 1 >= args.Length)
        {
            return;
        }

        var needle = args[index + 1];
        var match = FindWindowByTitle(needle);

        if (match.handle == IntPtr.Zero)
        {
            _tray?.SetTooltip($"WindowPip — no window matching \"{needle}\"");
            return;
        }

        _mirror?.Attach(match.handle, match.title);
    }

    private static unsafe (IntPtr handle, string title) FindWindowByTitle(string needle)
    {
        IntPtr found = IntPtr.Zero;
        string foundTitle = string.Empty;

        PInvoke.EnumWindows((hwnd, _) =>
        {
            if (!PInvoke.IsWindowVisible(hwnd))
            {
                return true;
            }

            var length = PInvoke.GetWindowTextLength(hwnd);
            if (length == 0)
            {
                return true;
            }

            var buffer = new StringBuilder(length + 1);
            fixed (char* p = new char[length + 1])
            {
                var copied = PInvoke.GetWindowText(hwnd, p, length + 1);
                if (copied == 0)
                {
                    return true;
                }

                buffer.Append(new string(p, 0, copied));
            }

            var title = buffer.ToString();
            if (title.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                found = hwnd;
                foundTitle = title;
                return false;
            }

            return true;
        },
        default);

        return (found, foundTitle);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _interaction?.Dispose();
        _overlay?.Dispose();
        _mirror?.Dispose();
        _frame?.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _messageWindow?.Dispose();
        _instanceGuard?.Dispose();
        base.OnExit(e);
    }
}

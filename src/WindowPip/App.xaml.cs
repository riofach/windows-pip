using System.IO;
using System.Windows;
using WindowPip.Config;
using WindowPip.Host;
using WindowPip.Interaction;
using WindowPip.Mirror;
using WindowPip.Overlay;
using WindowPip.Picker;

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

        // Owns its own HWND rather than borrowing the message-only one, because the
        // tray menu needs a foreground-capable owner. See TrayHost's remarks.
        _tray = new TrayHost();
        _tray.DetachRequested += OnDetach;

        // Posted rather than called straight through. The request arrives from inside
        // the tray window's message hook, and shutting down disposes that very
        // window -- so the hook and the menu's modal loop have to unwind first.
        _tray.ExitRequested += () => Dispatcher.BeginInvoke(new Action(() => Shutdown()));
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
        _mirror.Attached += title =>
        {
            _interaction.Start(title);
            _tray.CanDetach = true;
        };

        _mirror.Detached += () =>
        {
            _interaction.Stop();
            _tray.CanDetach = false;
        };

        // On drag release, not on every geometry change: one file write per drag
        // rather than one per mouse movement (R15).
        _interaction.DragCompleted += SaveFrameGeometry;

        RestoreFrameGeometry();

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

    }

    private void OnMessage(WindowMessage message) => _hotkeys?.TryHandle(message);

    /// <summary>R10, F1: open the picker and mirror whatever it returns.</summary>
    private void OnSummon() =>
        PickerWindow.Open(
            _mirror?.CurrentSource ?? IntPtr.Zero,
            (handle, title) => _mirror?.Attach(handle, title));

    /// <summary>R12, F4: detach without opening the picker.</summary>
    private void OnDetach() => _mirror?.Detach();

    /// <summary>
    /// Puts the frame back where it was left, on the display it was left on (R15, R17).
    /// </summary>
    /// <remarks>
    /// Runs before any attach, so the aspect re-fit that attaching performs starts from
    /// the restored position and width rather than from the default corner.
    /// </remarks>
    private void RestoreFrameGeometry()
    {
        if (_frame is null || !FramePlacement.IsUsable(Config.Frame))
        {
            return;
        }

        var saved = Config.Frame!;

        // The recorded display when it is still attached, the primary one when it is
        // not. A saved position belongs to the desktop rather than to a display, so a
        // frame from an unplugged monitor carries coordinates pointing at nothing --
        // which is what the containment inside FromConfig is there to rescue.
        var display = DisplayIdentity.Find(saved.DisplayId) ?? DisplayIdentity.Primary();

        // The target display's scale, not the frame's. At startup the frame has not
        // moved yet, so its own scale is the primary display's -- and restoring a
        // 150%-display frame at 100% would bring it back two-thirds the size it was
        // left. Invisible on a single-monitor machine, which is why it is spelled out.
        _frame.SetBounds(FramePlacement.FromConfig(saved, display.Scale, display.WorkArea));
    }

    private void SaveFrameGeometry()
    {
        if (_frame is null)
        {
            return;
        }

        Config = Config with
        {
            Frame = FramePlacement.ToConfig(
                _frame.Bounds,
                _frame.DpiScale,
                DisplayIdentity.ForWindow(_frame.Handle)),
        };

        try
        {
            ConfigStore.Save(Config);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing a remembered position is not worth taking the app down for, and
            // there is no window to report it in.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // The frame may have been moved by a DPI change or a monitor going away rather
        // than by a drag, and neither of those raises DragCompleted.
        SaveFrameGeometry();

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

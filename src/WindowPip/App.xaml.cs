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

    }

    private void OnMessage(WindowMessage message) => _hotkeys?.TryHandle(message);

    /// <summary>R10, F1: open the picker and mirror whatever it returns.</summary>
    private void OnSummon() =>
        PickerWindow.Open(
            _mirror?.CurrentSource ?? IntPtr.Zero,
            (handle, title) => _mirror?.Attach(handle, title));

    /// <summary>R12, F4: detach without opening the picker.</summary>
    private void OnDetach() => _mirror?.Detach();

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

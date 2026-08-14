using System.Windows;
using WindowPip.Config;
using WindowPip.Host;

namespace WindowPip;

public partial class App : Application
{
    private SingleInstanceGuard? _instanceGuard;
    private MessageOnlyWindow? _messageWindow;
    private HotkeyRegistrar? _hotkeys;
    private TrayHost? _tray;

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
        _tray.Show("WindowPip — idle");

        _hotkeys = new HotkeyRegistrar(_messageWindow.Handle);
        _hotkeys.Register(HotkeySpec.ParseOrDefault(Config.SummonHotkey, "Ctrl+Alt+P"), OnSummon);
        _hotkeys.Register(HotkeySpec.ParseOrDefault(Config.DetachHotkey, "Ctrl+Alt+O"), OnDetach);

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

    // U5 replaces this with the picker.
    private void OnSummon() => _tray?.SetTooltip("WindowPip — summon pressed");

    // U4 wires this to MirrorController.Detach (R12, F4).
    private void OnDetach() => _tray?.SetTooltip("WindowPip — idle");

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _messageWindow?.Dispose();
        _instanceGuard?.Dispose();
        base.OnExit(e);
    }
}

using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace WindowPip.Picker;

/// <summary>
/// The keyboard-driven source picker (R10, F1). Summoned by hotkey over whatever the
/// user is working in, and gone again in a keystroke.
/// </summary>
/// <remarks>
/// It is the one window in this app that deliberately takes focus. Everything else --
/// the frame, the hover overlay -- is built not to, because glancing at a mirror must
/// never move focus away from the editor. Choosing a source is the opposite: it is a
/// deliberate act, and the user's next keystrokes belong to it.
/// <para>
/// WPF all the way down, and that is fine here for the same reason it is fine for the
/// overlay: it is its own top-level window and shares no pixels with the compositor's
/// mirror (KTD2).
/// </para>
/// </remarks>
internal sealed partial class PickerWindow : Window
{
    /// <summary>
    /// Deliberately below the 150-300 ms that micro-interaction guidance suggests.
    /// This window is summoned by muscle memory rather than looked for, so its
    /// entrance is felt as latency rather than as polish.
    /// </summary>
    private static readonly Duration FadeIn = new(TimeSpan.FromMilliseconds(90));

    private static PickerWindow? _open;

    private readonly IntPtr _currentSource;
    private readonly Action<IntPtr, string> _onPicked;
    private readonly IntPtr _previousForeground;

    private IReadOnlyList<WindowRecord>? _records;
    private bool _ready;
    private bool _closing;

    private PickerWindow(IntPtr currentSource, Action<IntPtr, string> onPicked)
    {
        InitializeComponent();

        _currentSource = currentSource;
        _onPicked = onPicked;
        Loaded += OnLoaded;

        // Captured before this window can possibly take it, so Escape can put focus
        // back exactly where it came from rather than wherever Windows decides.
        _previousForeground = PInvoke.GetForegroundWindow();

        Opacity = 0;
    }

    /// <summary>
    /// Opens the picker, or brings the existing one forward. A second hotkey press
    /// while it is open must not stack a second copy behind the first.
    /// </summary>
    public static void Open(IntPtr currentSource, Action<IntPtr, string> onPicked)
    {
        if (_open is { } existing)
        {
            existing.Activate();
            return;
        }

        _open = new PickerWindow(currentSource, onPicked);
        _open.Show();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // The frame is topmost, so a picker that merely activated would open behind
        // the thing it is meant to replace the contents of.
        var handle = new WindowInteropHelper(this).Handle;
        PInvoke.SetForegroundWindow((HWND)handle);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);

        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);

        // Not before the window has actually appeared. Activation can bounce while the
        // window is coming up, and dismissing on that would close the picker between
        // the hotkey and the first frame -- looking exactly like the hotkey failed.
        if (!_ready)
        {
            return;
        }

        // Clicking away is a dismissal. A palette that lingered after the user moved
        // on would be one more thing to close.
        Dismiss(restoreFocus: false);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Refresh();
        PositionOnScreen();
        _ready = true;

        if (SystemParameters.ClientAreaAnimation)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, FadeIn));
        }
        else
        {
            Opacity = 1;
        }
    }

    /// <summary>
    /// Horizontally centred and set high on the screen rather than in the middle,
    /// which is where the eye already is when a palette is summoned.
    /// </summary>
    /// <remarks>
    /// Primary work area only. Placing it on the display holding the cursor needs the
    /// display plumbing U7 introduces, and doing it twice is worse than doing it once.
    /// </remarks>
    private void PositionOnScreen()
    {
        var area = SystemParameters.WorkArea;

        Left = area.Left + ((area.Width - ActualWidth) / 2);
        Top = area.Top + (area.Height * 0.18);
    }

    private void OnSearchChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        Placeholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        Refresh();
    }

    private void Refresh()
    {
        // Probed once per summon, not per keystroke. Re-enumerating as the user types
        // would be wasteful, and worse: rows would appear and vanish as other apps came
        // and went, moving the target out from under the next keypress.
        _records ??= WindowEnumerator.Enumerate();

        var entries = WindowListFilter.Build(_records, _currentSource, SearchBox.Text);

        Results.ItemsSource = entries;

        var empty = entries.Count == 0;
        EmptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Results.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;

        EmptyTitle.Text = SearchBox.Text.Length == 0
            ? "No windows available to mirror."
            : $"Nothing matches “{SearchBox.Text.Trim()}”.";

        // Selection resets to the first usable row whenever the list changes, so Enter
        // always means "the row I am looking at" rather than a stale index.
        Results.SelectedIndex = FirstSelectable(entries);
        ScrollSelectionIntoView();
    }

    private static int FirstSelectable(IReadOnlyList<PickerEntry> entries)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].IsSelectable)
            {
                return i;
            }
        }

        return -1;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Dismiss(restoreFocus: true);
                e.Handled = true;
                return;

            case Key.Enter:
                Commit();
                e.Handled = true;
                return;

            case Key.Down:
                MoveSelection(1);
                e.Handled = true;
                return;

            case Key.Up:
                MoveSelection(-1);
                e.Handled = true;
                return;

            default:
                base.OnPreviewKeyDown(e);
                return;
        }
    }

    /// <summary>
    /// Steps to the next selectable row, wrapping. Unavailable rows are stepped over
    /// rather than landed on, so Enter is never an action that does nothing -- they
    /// stay on screen and keep explaining themselves.
    /// </summary>
    private void MoveSelection(int delta)
    {
        if (Results.ItemsSource is not IReadOnlyList<PickerEntry> entries || entries.Count == 0)
        {
            return;
        }

        var index = Results.SelectedIndex;

        for (var step = 0; step < entries.Count; step++)
        {
            index = ((index + delta) % entries.Count + entries.Count) % entries.Count;

            if (entries[index].IsSelectable)
            {
                Results.SelectedIndex = index;
                ScrollSelectionIntoView();
                return;
            }
        }
    }

    private void ScrollSelectionIntoView()
    {
        if (Results.SelectedItem is { } selected)
        {
            Results.ScrollIntoView(selected);
        }
    }

    private void Commit()
    {
        if (Results.SelectedItem is not PickerEntry { IsSelectable: true } entry)
        {
            return;
        }

        var handle = entry.Window.Handle;
        var title = entry.Window.Title;

        // Focus goes back to the editor, not to the frame: attaching a mirror is not a
        // reason to leave the user somewhere they did not ask to be.
        Dismiss(restoreFocus: true);

        _onPicked(handle, title);
    }

    private void Dismiss(bool restoreFocus)
    {
        if (_closing)
        {
            return;
        }

        _closing = true;

        if (restoreFocus && _previousForeground != IntPtr.Zero)
        {
            PInvoke.SetForegroundWindow((HWND)_previousForeground);
        }

        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        if (ReferenceEquals(_open, this))
        {
            _open = null;
        }
    }
}

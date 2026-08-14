using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using WindowPip.Mirror;

namespace WindowPip.Overlay;

/// <summary>
/// The hover indicator: a second top-level window owned by the frame, shown while the
/// pointer is on the frame and the frame is big enough to annotate (R7, R9, KTD5).
/// </summary>
/// <remarks>
/// It has to be a separate window because the compositor draws the mirror above
/// anything the frame paints, so there is no way to draw on top from inside the frame.
/// Ownership rather than topmost-ness is the load-bearing part: the window manager
/// keeps an owned window above its owner, which removes the z-order fight between two
/// topmost peers entirely.
/// <para>
/// <b>It is never clickable.</b> WS_EX_TRANSPARENT is set once and never cleared. An
/// overlay that could take a click would contradict AE4, which requires a click
/// without the modifier to reach the editor underneath -- and the overlay sits exactly
/// where that click lands. So this is an indicator and nothing else; everything
/// actionable is a modifier-held drag on the frame itself.
/// </para>
/// <para>
/// Unlike the frame, this window is WPF all the way down, and that is allowed because
/// it is its own window: WPF and Win32 content never share one (KTD2).
/// </para>
/// </remarks>
internal sealed class OverlayWindow : IDisposable
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    private readonly Window _window;
    private readonly TextBlock _caption;
    private readonly Border _captionBar;

    private bool _shown;
    private bool _disposed;

    public OverlayWindow(IntPtr owner)
    {
        _caption = new TextBlock
        {
            Foreground = Brushes.White,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };

        _captionBar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x14, 0x14, 0x16)),
            Padding = new Thickness(8, 4, 8, 4),
            CornerRadius = new CornerRadius(0, 0, 3, 3),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = _caption,
        };

        _window = new Window
        {
            // AllowsTransparency needs WindowStyle.None, and together they are what
            // let the untouched middle of the overlay show the mirror through.
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowActivated = false,
            ShowInTaskbar = false,
            Topmost = true,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = new Grid
            {
                Children =
                {
                    new Border
                    {
                        BorderBrush = new SolidColorBrush(Color.FromArgb(0xE0, 0x4C, 0x9A, 0xFF)),
                        BorderThickness = new Thickness(2),
                        CornerRadius = new CornerRadius(3),
                    },
                    _captionBar,
                },
            },
        };

        new WindowInteropHelper(_window).Owner = owner;

        _window.SourceInitialized += (_, _) => ApplyStyles();
    }

    /// <summary>
    /// Places the overlay exactly over the frame. Device pixels, like the frame's own
    /// geometry -- going through WPF's logical Left/Top would mean a scale conversion
    /// on every move for no benefit.
    /// </summary>
    public void SetBounds(RectD bounds)
    {
        var hwnd = Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        PInvoke.SetWindowPos(
            (HWND)hwnd,
            HWND.Null,
            (int)Math.Round(bounds.X),
            (int)Math.Round(bounds.Y),
            (int)Math.Round(bounds.Width),
            (int)Math.Round(bounds.Height),
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    /// <summary>The source's name, so a glance says what is being mirrored.</summary>
    public void SetCaption(string? title)
    {
        var text = string.IsNullOrWhiteSpace(title) ? "WindowPip" : title;

        _caption.Text = text;
        _captionBar.Visibility = Visibility.Visible;
    }

    public void Show(RectD bounds)
    {
        if (!_shown)
        {
            _shown = true;

            // ShowActivated is already false, so this does not steal focus from the
            // editor -- which is the whole point of the tool (Success Criteria).
            _window.Show();

            // Re-asserted after the first Show for the same reason the frame carries a
            // comment about WS_EX_LAYERED: WPF rewrites the extended style while it
            // brings its render target up, and a bit set only at SourceInitialized can
            // be gone by the time the window is on screen. Cheap, and the failure it
            // prevents is the overlay swallowing the click that AE4 says must reach
            // the editor.
            ApplyStyles();
        }

        SetBounds(bounds);
        _window.Visibility = Visibility.Visible;
    }

    public void Hide()
    {
        if (_shown)
        {
            _window.Visibility = Visibility.Collapsed;
        }
    }

    private IntPtr Handle => new WindowInteropHelper(_window).Handle;

    private void ApplyStyles()
    {
        var hwnd = Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var style = PInvoke.GetWindowLongPtr((HWND)hwnd, (WINDOW_LONG_PTR_INDEX)GwlExStyle);
        var updated = style | WsExTransparent | WsExToolWindow | WsExNoActivate;

        if (updated == style)
        {
            return;
        }

        PInvoke.SetWindowLongPtr((HWND)hwnd, (WINDOW_LONG_PTR_INDEX)GwlExStyle, updated);

        // Same documented cache as the frame's input-transparency toggle: a style
        // change does not take hold until SetWindowPos is called.
        PInvoke.SetWindowPos(
            (HWND)hwnd,
            HWND.Null,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE
            | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOZORDER
            | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.Close();
    }
}

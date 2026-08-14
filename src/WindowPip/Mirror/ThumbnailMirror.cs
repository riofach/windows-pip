using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace WindowPip.Mirror;

/// <summary>
/// The render seam (KTD1). Every compositor call in the app lives here, behind
/// Attach / SetDestination / SourceSize / Detach.
/// </summary>
/// <remarks>
/// The invariant that makes the seam real: the destination window never paints its
/// own client area -- the render path owns those pixels. A future frame-capture
/// path replaces this class and honours the same invariant.
/// </remarks>
internal sealed class ThumbnailMirror : IDisposable
{
    // DWM_TNP_* flags. Stable ABI values; naming them here avoids threading the
    // metadata constants through every call site.
    private const uint TnpRectDestination = 0x00000001;
    private const uint TnpVisible = 0x00000008;
    private const uint TnpSourceClientAreaOnly = 0x00000010;

    // The metadata models the thumbnail handle as a bare nint, not a typed handle.
    private nint _thumbnail;
    private bool _disposed;

    public bool IsAttached => _thumbnail != 0;

    /// <summary>The source's own size, which drives the frame's aspect ratio.</summary>
    public SizeD SourceSize { get; private set; }

    /// <summary>
    /// Registers a mirror of <paramref name="source"/> into <paramref name="destination"/>.
    /// Returns false when registration fails -- a window can close between the picker
    /// enumerating it and the user committing, and that race must not leave a live
    /// frame with nothing in it.
    /// </summary>
    public bool Attach(IntPtr destination, IntPtr source)
    {
        Detach();

        var hr = PInvoke.DwmRegisterThumbnail((HWND)destination, (HWND)source, out var thumbnail);
        if (hr.Failed || thumbnail == 0)
        {
            return false;
        }

        _thumbnail = thumbnail;

        if (PInvoke.DwmQueryThumbnailSourceSize(_thumbnail, out var size).Succeeded)
        {
            SourceSize = new SizeD(size.cx, size.cy);
        }

        return true;
    }

    /// <summary>
    /// Points the mirror at a rectangle in the destination window's client space.
    /// Called on every geometry change, not only at attach: otherwise resizing the
    /// frame moves its borders while the image stays at its old size.
    /// </summary>
    public void SetDestination(RectD clientRect)
    {
        if (!IsAttached)
        {
            return;
        }

        var properties = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = TnpRectDestination | TnpVisible | TnpSourceClientAreaOnly,
            rcDestination = new RECT
            {
                left = (int)Math.Round(clientRect.X),
                top = (int)Math.Round(clientRect.Y),
                right = (int)Math.Round(clientRect.X + clientRect.Width),
                bottom = (int)Math.Round(clientRect.Y + clientRect.Height),
            },
            fVisible = true,

            // Drops the source's title bar and border for free, which is what keeps
            // the frame looking like a video rather than a shrunken window.
            fSourceClientAreaOnly = true,
        };

        PInvoke.DwmUpdateThumbnailProperties(_thumbnail, in properties);
    }

    /// <summary>Re-reads the source size; the source can change shape while mirrored.</summary>
    public SizeD RefreshSourceSize()
    {
        if (IsAttached && PInvoke.DwmQueryThumbnailSourceSize(_thumbnail, out var size).Succeeded)
        {
            SourceSize = new SizeD(size.cx, size.cy);
        }

        return SourceSize;
    }

    public void Detach()
    {
        if (_thumbnail == 0)
        {
            return;
        }

        PInvoke.DwmUnregisterThumbnail(_thumbnail);
        _thumbnail = default;
        SourceSize = default;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Detach();
    }
}

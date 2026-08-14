using WindowPip.Mirror;

namespace WindowPip.Picker;

/// <summary>Why a listed window cannot be mirrored right now.</summary>
public enum WindowAvailability
{
    Available,

    /// <summary>Minimized. The compositor keeps the last surface, so it would mirror a frozen image (R18, AE1).</summary>
    Minimized,

    /// <summary>
    /// Opted out of being captured. Registers successfully and then renders blank,
    /// which is the silent failure R11 exists to prevent (KTD6).
    /// </summary>
    NotCapturable,
}

/// <summary>
/// One candidate window, probed once. Deliberately a plain record carrying everything
/// <see cref="WindowListFilter"/> needs, so the filter never calls back into Win32 and
/// stays a pure function over data.
/// </summary>
/// <remarks>
/// <paramref name="RootOwner"/> is the root *owner* rather than the root ancestor: the
/// documented alt-tab walk starts from the owner chain, and the two differ for exactly
/// the owned-dialog case the walk exists to resolve.
/// </remarks>
public readonly record struct WindowRecord(
    IntPtr Handle,
    string Title,
    string Executable,
    IntPtr RootAncestor,
    IntPtr RootOwner,
    IntPtr Owner,
    IntPtr LastActivePopup,
    bool IsVisible,
    bool IsIconic,
    uint CloakValue,
    bool IsToolWindow,
    bool IsAppWindow,
    bool ExcludedFromCapture,
    RectD Bounds)
{
    /// <summary>Nonzero means alive but not composited: a suspended app, or another virtual desktop.</summary>
    public bool IsCloaked => CloakValue != 0;

    public bool IsOwned => Owner != IntPtr.Zero;
}

/// <summary>A row in the picker: a window, whether it can be used, and whether it is the current source.</summary>
public sealed record PickerEntry(WindowRecord Window, WindowAvailability Availability, bool IsCurrentSource)
{
    public bool IsSelectable => Availability == WindowAvailability.Available;

    public bool IsUnavailable => !IsSelectable;

    /// <summary>
    /// Shown on the row itself rather than only conveyed by dimming, so the reason a
    /// window cannot be picked never depends on noticing a colour difference.
    /// </summary>
    public string? UnavailableReason => Availability switch
    {
        WindowAvailability.Minimized => "Minimized — restore it first",
        WindowAvailability.NotCapturable => "Blocked from capture by the app",
        _ => null,
    };
}

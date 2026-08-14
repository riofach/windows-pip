namespace WindowPip.Picker;

/// <summary>
/// Turns probed windows into the rows the picker shows. Pure, and the main testable
/// seam in the app (KTD6): every rule about what counts as a user-facing window lives
/// here rather than being spread through the UI.
/// </summary>
/// <remarks>
/// The inclusion rules follow the documented alt-tab walk rather than an intuition
/// about what looks like an application. Visibility alone is not enough -- it returns
/// phantom store-app windows the user never opened -- so cloak state and the owner
/// chain both get a say.
/// <para>
/// Two cases are annotated rather than excluded: a minimized window, and one that has
/// opted out of capture. Hiding either would leave the user hunting for a window that
/// is plainly on screen, so they are listed and marked instead.
/// </para>
/// </remarks>
public static class WindowListFilter
{
    /// <summary>
    /// Shell surfaces that pass every structural check and are still not windows
    /// anyone means to mirror. Most are cloaked when idle and already gone by the time
    /// this runs; this is the second line, not the first.
    /// </summary>
    private static readonly HashSet<string> ShellInternals = new(StringComparer.OrdinalIgnoreCase)
    {
        "TextInputHost.exe",
        "SearchHost.exe",
        "StartMenuExperienceHost.exe",
        "ShellExperienceHost.exe",
        "PeopleExperienceHost.exe",
        "LockApp.exe",
    };

    /// <summary>Guards the owner walk against a cycle in windows another process controls.</summary>
    private const int MaxOwnerWalk = 32;

    public static IReadOnlyList<PickerEntry> Build(
        IReadOnlyList<WindowRecord> records,
        IntPtr currentSource = default,
        string? filterText = null)
    {
        var byHandle = records.ToDictionary(r => r.Handle);

        var entries = new List<PickerEntry>();

        foreach (var record in records)
        {
            if (!IsUserFacing(record, byHandle))
            {
                continue;
            }

            if (!Matches(record, filterText))
            {
                continue;
            }

            entries.Add(new PickerEntry(
                record,
                Classify(record),
                IsCurrentSource: currentSource != IntPtr.Zero && record.Handle == currentSource));
        }

        // Selectable first, then alphabetically. A list whose order changed with the
        // z-order would move the row under the user's fingers between summons.
        return entries
            .OrderByDescending(e => e.IsCurrentSource)
            .ThenByDescending(e => e.IsSelectable)
            .ThenBy(e => e.Window.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Ordered cheapest-and-most-eliminating first.</summary>
    private static bool IsUserFacing(WindowRecord record, Dictionary<IntPtr, WindowRecord> byHandle)
    {
        if (!record.IsVisible)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(record.Title))
        {
            return false;
        }

        // A window alive but not being composited: a suspended store app, or one on
        // another virtual desktop. Visibility alone does not catch these.
        if (record.IsCloaked)
        {
            return false;
        }

        if (record.Bounds.Width <= 0 || record.Bounds.Height <= 0)
        {
            return false;
        }

        if (record.RootAncestor != record.Handle)
        {
            return false;
        }

        if (ShellInternals.Contains(record.Executable))
        {
            return false;
        }

        // A tool window is chrome -- a palette or a toolbar -- unless the app has
        // explicitly asked for it to be treated as a window in its own right.
        if (record.IsToolWindow && !record.IsAppWindow)
        {
            return false;
        }

        if (record.IsOwned && !record.IsAppWindow)
        {
            return IsLastActivePopup(record, byHandle);
        }

        // An unowned window whose chain is currently represented by one of its popups
        // must stand aside, or the app appears twice.
        return !IsRepresentedByAPopup(record, byHandle);
    }

    /// <summary>
    /// The documented walk: start at the root owner and follow last-active-popup until
    /// it lands on a visible window. Whichever window that is represents the chain.
    /// </summary>
    private static bool IsLastActivePopup(WindowRecord record, Dictionary<IntPtr, WindowRecord> byHandle) =>
        Representative(record.RootOwner, byHandle) == record.Handle;

    private static bool IsRepresentedByAPopup(WindowRecord record, Dictionary<IntPtr, WindowRecord> byHandle)
    {
        var representative = Representative(record.Handle, byHandle);

        return representative != IntPtr.Zero && representative != record.Handle;
    }

    private static IntPtr Representative(IntPtr start, Dictionary<IntPtr, WindowRecord> byHandle)
    {
        var walk = start;

        for (var step = 0; step < MaxOwnerWalk; step++)
        {
            if (!byHandle.TryGetValue(walk, out var current))
            {
                return walk;
            }

            var last = current.LastActivePopup;

            if (byHandle.TryGetValue(last, out var popup) && popup.IsVisible)
            {
                return last;
            }

            if (last == walk || last == IntPtr.Zero)
            {
                return walk;
            }

            walk = last;
        }

        return start;
    }

    private static WindowAvailability Classify(WindowRecord record)
    {
        // Capture opt-out is reported ahead of minimize because it is the permanent
        // condition: restoring the window would fix one and not the other.
        if (record.ExcludedFromCapture)
        {
            return WindowAvailability.NotCapturable;
        }

        return record.IsIconic ? WindowAvailability.Minimized : WindowAvailability.Available;
    }

    private static bool Matches(WindowRecord record, string? filterText)
    {
        if (string.IsNullOrWhiteSpace(filterText))
        {
            return true;
        }

        var needle = filterText.Trim();

        // Executable as well as title, because the title is whatever document happens
        // to be open and the executable is the thing the user is actually thinking of.
        return record.Title.Contains(needle, StringComparison.CurrentCultureIgnoreCase)
            || record.Executable.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }
}

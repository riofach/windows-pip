namespace WindowPip.Interaction;

/// <summary>
/// The modifier key that makes the click-through frame interactive (R8), resolved
/// from its name in the config file to the virtual-key codes to test.
/// </summary>
/// <remarks>
/// Separate from <see cref="Host.HotkeySpec"/> on purpose. A hotkey is registered with
/// the system and fires once; this is a key whose *held* state is sampled every tick,
/// so it resolves to raw virtual-key codes rather than to hotkey modifier flags.
/// <para>
/// Kept free of generated interop so the parse is testable without Win32: a typo in
/// the config silently disabling the grab, with no way to move the frame and no error
/// anywhere, is the failure worth a test.
/// </para>
/// </remarks>
internal readonly record struct GrabModifier(string Text, ushort Primary, ushort Secondary)
{
    private const ushort VkShift = 0x10;
    private const ushort VkControl = 0x11;
    private const ushort VkMenu = 0x12;
    private const ushort VkLWin = 0x5B;
    private const ushort VkRWin = 0x5C;

    public static bool TryParse(string? spec, out GrabModifier result)
    {
        result = default;

        // Windows has one virtual key covering both Shift keys, both Ctrl keys and
        // both Alt keys -- but none covering both Windows keys, which is why this
        // carries a second code rather than a single one.
        result = spec?.Trim().ToLowerInvariant() switch
        {
            "shift" => new GrabModifier("Shift", VkShift, 0),
            "ctrl" or "control" => new GrabModifier("Ctrl", VkControl, 0),
            "alt" => new GrabModifier("Alt", VkMenu, 0),
            "win" or "windows" => new GrabModifier("Win", VkLWin, VkRWin),
            _ => default,
        };

        return result.Primary != 0;
    }

    /// <summary>Parses <paramref name="spec"/>, falling back to <paramref name="fallback"/>.</summary>
    public static GrabModifier ParseOrDefault(string? spec, string fallback)
    {
        if (TryParse(spec, out var parsed))
        {
            return parsed;
        }

        // The fallback is a compile-time constant we control, so this must succeed.
        TryParse(fallback, out var result);
        return result;
    }

    public override string ToString() => Text;
}

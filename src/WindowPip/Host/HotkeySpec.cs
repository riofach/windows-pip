using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace WindowPip.Host;

/// <summary>
/// A parsed hotkey combination, e.g. "Ctrl+Alt+P".
/// </summary>
/// <remarks>
/// MOD_NOREPEAT is always included. Without it, holding the combination down
/// auto-repeats and the picker reopens on every repeat.
/// </remarks>
internal readonly record struct HotkeySpec(HOT_KEY_MODIFIERS Modifiers, uint VirtualKey, string Text)
{
    public static bool TryParse(string? spec, out HotkeySpec result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(spec))
        {
            return false;
        }

        var parts = spec.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        var modifiers = HOT_KEY_MODIFIERS.MOD_NOREPEAT;

        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= HOT_KEY_MODIFIERS.MOD_CONTROL; break;
                case "alt": modifiers |= HOT_KEY_MODIFIERS.MOD_ALT; break;
                case "shift": modifiers |= HOT_KEY_MODIFIERS.MOD_SHIFT; break;
                case "win" or "windows": modifiers |= HOT_KEY_MODIFIERS.MOD_WIN; break;
                default: return false;
            }
        }

        if (!TryParseKey(parts[^1], out var vk))
        {
            return false;
        }

        // A bare key with no real modifier would swallow that key system-wide.
        if ((modifiers & ~HOT_KEY_MODIFIERS.MOD_NOREPEAT) == 0)
        {
            return false;
        }

        result = new HotkeySpec(modifiers, vk, spec.Trim());
        return true;
    }

    /// <summary>Parses <paramref name="spec"/>, falling back to <paramref name="fallback"/>.</summary>
    public static HotkeySpec ParseOrDefault(string? spec, string fallback)
    {
        if (TryParse(spec, out var parsed))
        {
            return parsed;
        }

        // The fallback is a compile-time constant we control, so this must succeed.
        TryParse(fallback, out var result);
        return result;
    }

    private static bool TryParseKey(string key, out uint virtualKey)
    {
        virtualKey = 0;

        if (key.Length == 1)
        {
            var c = char.ToUpperInvariant(key[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                virtualKey = c;
                return true;
            }

            return false;
        }

        if (key.Length is 2 or 3 &&
            (key[0] is 'F' or 'f') &&
            int.TryParse(key[1..], out var n) &&
            n is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + n - 1); // VK_F1 == 0x70
            return true;
        }

        return false;
    }

    public override string ToString() => Text;
}

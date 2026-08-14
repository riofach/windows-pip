namespace WindowPip.Mirror;

/// <summary>
/// Builds the tray tooltip (R14). The frame carries no label of its own, so this
/// is the only place the current source and state are named.
/// </summary>
public static class TrayStatusText
{
    /// <summary>szTip holds 128 characters including its null terminator.</summary>
    public const int MaxLength = 127;

    private const string Prefix = "WindowPip";

    public static string For(string? sourceTitle, MirrorState state)
    {
        var text = state switch
        {
            MirrorState.Live when !string.IsNullOrWhiteSpace(sourceTitle)
                => $"{Prefix} — mirroring {sourceTitle}",
            MirrorState.Live
                => $"{Prefix} — mirroring",
            MirrorState.NotUpdating when !string.IsNullOrWhiteSpace(sourceTitle)
                => $"{Prefix} — {sourceTitle} (not updating)",
            MirrorState.NotUpdating
                => $"{Prefix} — not updating",
            _ => $"{Prefix} — idle",
        };

        return Truncate(text);
    }

    /// <summary>
    /// Cuts to what the shell buffer holds. A long window title is the normal way to
    /// overrun it, so this truncates rather than throwing or corrupting the string.
    /// </summary>
    public static string Truncate(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return text.Length <= MaxLength ? text : text[..MaxLength];
    }
}

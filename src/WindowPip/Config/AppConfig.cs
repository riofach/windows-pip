using System.Text.Json.Serialization;

namespace WindowPip.Config;

/// <summary>
/// The whole of the app's persisted state. Pure data: no file IO, no Win32, so
/// <see cref="ConfigStore"/> can be tested without touching disk.
/// </summary>
/// <remarks>
/// Defaults live in the property accessors, not in initialisers. A deserialiser
/// that omits a property does not necessarily run initialisers, which silently
/// produced nulls for anything absent from the file. Resolving in the getter makes
/// the default hold however the object was constructed.
/// </remarks>
public sealed record AppConfig
{
    public const int CurrentSchemaVersion = 1;

    public const string DefaultSummonHotkey = "Ctrl+Alt+P";
    public const string DefaultDetachHotkey = "Ctrl+Alt+O";
    public const string DefaultGrabModifier = "Alt";
    public const int DefaultControlThresholdWidth = 200;
    public const int DefaultMinFrameWidth = 96;

    private readonly int? _schemaVersion;
    private readonly string? _summonHotkey;
    private readonly string? _detachHotkey;
    private readonly string? _grabModifier;
    private readonly int? _controlThresholdWidth;
    private readonly int? _minFrameWidth;

    /// <summary>
    /// Written from the very first save so a later shape change has something to
    /// branch on. An unknown value loads what it recognises rather than discarding.
    /// </summary>
    public int SchemaVersion
    {
        get => _schemaVersion ?? CurrentSchemaVersion;
        init => _schemaVersion = value;
    }

    /// <summary>Opens the window picker.</summary>
    public string SummonHotkey
    {
        get => _summonHotkey ?? DefaultSummonHotkey;
        init => _summonHotkey = value;
    }

    /// <summary>Detaches the current mirror without opening the picker (R12).</summary>
    public string DetachHotkey
    {
        get => _detachHotkey ?? DefaultDetachHotkey;
        init => _detachHotkey = value;
    }

    /// <summary>Held to make the click-through frame interactive (R8).</summary>
    public string GrabModifier
    {
        get => _grabModifier ?? DefaultGrabModifier;
        init => _grabModifier = value;
    }

    /// <summary>
    /// Below this width in logical pixels the hover indicator is suppressed (R9).
    /// Tuned against a real frame; see the plan's Outstanding Questions.
    /// </summary>
    public int ControlThresholdWidth
    {
        get => _controlThresholdWidth ?? DefaultControlThresholdWidth;
        init => _controlThresholdWidth = value;
    }

    /// <summary>Smallest frame width the user can drag to, in logical pixels (R6).</summary>
    public int MinFrameWidth
    {
        get => _minFrameWidth ?? DefaultMinFrameWidth;
        init => _minFrameWidth = value;
    }

    /// <summary>Remembered frame geometry, or null before the first attach (R15).</summary>
    public FrameGeometryConfig? Frame { get; init; }

    // Compare resolved values, not backing fields. The generated record equality
    // would call a defaulted config unequal to an identical one that happened to
    // set the same value explicitly -- which is every config that has been through
    // a save/load cycle.
    public bool Equals(AppConfig? other) =>
        other is not null
        && SchemaVersion == other.SchemaVersion
        && SummonHotkey == other.SummonHotkey
        && DetachHotkey == other.DetachHotkey
        && GrabModifier == other.GrabModifier
        && ControlThresholdWidth == other.ControlThresholdWidth
        && MinFrameWidth == other.MinFrameWidth
        && Frame == other.Frame;

    public override int GetHashCode() => HashCode.Combine(
        SchemaVersion,
        SummonHotkey,
        DetachHotkey,
        GrabModifier,
        ControlThresholdWidth,
        MinFrameWidth,
        Frame);
}

/// <summary>
/// Frame placement in logical units plus the display it belonged to.
/// Never device pixels: the same frame on a differently-scaled display would
/// otherwise change physical size (KTD7).
/// </summary>
public sealed record FrameGeometryConfig
{
    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }

    /// <summary>
    /// Hardware-derived display identity. Never a device name like \\.\DISPLAY1 and
    /// never a screen index -- both are positions in an enumeration that reshuffle on
    /// dock, undock, and replug, which is the exact scenario R17 exists to survive.
    /// </summary>
    public string? DisplayId { get; init; }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppConfig))]
internal sealed partial class AppConfigJsonContext : JsonSerializerContext;

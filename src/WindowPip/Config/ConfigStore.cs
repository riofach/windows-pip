using System.IO;
using System.Text.Json;

namespace WindowPip.Config;

/// <summary>
/// Serialisation split from file IO so the round-trip and malformed-input rules can
/// be tested without a disk. <see cref="Serialize"/> / <see cref="TryDeserialize"/>
/// are pure; only <see cref="Load"/> and <see cref="Save"/> touch the filesystem.
/// </summary>
public static class ConfigStore
{
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WindowPip",
        "config.json");

    public static string Serialize(AppConfig config) =>
        JsonSerializer.Serialize(config, AppConfigJsonContext.Default.AppConfig);

    /// <summary>
    /// Parses config text. Returns false for anything unreadable so the caller can
    /// tell a genuinely absent file from a torn one, and hands back defaults either
    /// way -- the app has no window and no tray icon yet when this runs, so an
    /// exception here would be invisible.
    /// </summary>
    public static bool TryDeserialize(string? json, out AppConfig config)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            config = new AppConfig();
            return false;
        }

        try
        {
            config = JsonSerializer.Deserialize(json, AppConfigJsonContext.Default.AppConfig)
                     ?? new AppConfig();
            return true;
        }
        catch (JsonException)
        {
            config = new AppConfig();
            return false;
        }
    }

    public static AppConfig Deserialize(string? json)
    {
        TryDeserialize(json, out var config);
        return config;
    }

    /// <summary>
    /// Loads config, falling back to defaults when the file is missing, empty, or
    /// torn. A torn file is renamed aside rather than deleted so it stays
    /// inspectable -- a crash during the save that happens on every drag release is
    /// the normal way to produce one.
    /// </summary>
    public static AppConfig Load(string? path = null)
    {
        path ??= DefaultPath;

        string json;
        try
        {
            if (!File.Exists(path))
            {
                return new AppConfig();
            }

            json = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new AppConfig();
        }

        if (TryDeserialize(json, out var config))
        {
            return config;
        }

        // Present but unparseable: move it aside so the next save starts clean.
        if (!string.IsNullOrWhiteSpace(json))
        {
            TryQuarantine(path);
        }

        return config;
    }

    /// <summary>
    /// Writes to a temp file and moves it into place, so an interrupted save leaves
    /// the previous config intact instead of a half-written one.
    /// </summary>
    public static void Save(AppConfig config, string? path = null)
    {
        path ??= DefaultPath;

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(config));
        File.Move(temp, path, overwrite: true);
    }

    private static void TryQuarantine(string path)
    {
        try
        {
            File.Move(path, path + ".bad", overwrite: true);
        }
        catch (IOException)
        {
            // Best effort. A quarantine failure must not stop the app from starting.
        }
    }
}

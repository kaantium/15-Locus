using System.IO;
using System.Security;
using System.Text.Json;

namespace FileBench.App.Services;

/// <summary>What the user chose. A null language follows Windows; the theme is light unless chosen otherwise.</summary>
public sealed record UserSettings
{
    public const string Light = "light";
    public const string Dark = "dark";
    public const string System = "system";

    public string? Language { get; init; }

    public string Theme { get; init; } = Light;

    public bool ReduceMotion { get; init; }

    /// <summary>Null follows Windows.</summary>
    public bool? DarkChoice => Theme == System ? null : Theme == Dark;
}

/// <summary>
/// The application's own settings file, %APPDATA%\FileBench\settings.json. It is the only file the
/// interface writes, and no user file: a file that is there but cannot be read as settings, when it was
/// loaded or when it is to be saved, is left as it is. None of this stops the application.
/// </summary>
public sealed class SettingsStore(string path)
{
    // Far more than three values need; a larger file is not ours.
    private const long MaxLength = 64 * 1024;

    // Set when Load met a file it could not read: what is in it is unknown, so it is never replaced.
    private bool _keep;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileBench", "settings.json");

    public string FilePath { get; } = path;

    public UserSettings Load()
    {
        var settings = Read();
        _keep |= settings is null && Occupied();
        return settings ?? new UserSettings();
    }

    private bool Occupied() => File.Exists(FilePath) || Directory.Exists(FilePath);

    // Null when there is no file, or when it is not one of ours.
    private UserSettings? Read()
    {
        try
        {
            var file = new FileInfo(FilePath);
            if (!file.Exists || file.Length > MaxLength)
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(FilePath));
            var root = document.RootElement;

            // Some other program's JSON is not ours either: only our names, and at least one of them.
            if (root.ValueKind != JsonValueKind.Object
                || !root.EnumerateObject().Any()
                || root.EnumerateObject().Any(p => p.Name is not ("language" or "theme" or "reduceMotion")))
            {
                return null;
            }

            // Each value stands on its own: one bad entry does not discard the others.
            var settings = new UserSettings();
            if (Text(root, "language") is "tr" or "en")
            {
                settings = settings with { Language = Text(root, "language") };
            }

            if (Text(root, "theme") is UserSettings.Light or UserSettings.Dark or UserSettings.System)
            {
                settings = settings with { Theme = Text(root, "theme")! };
            }

            if (root.TryGetProperty("reduceMotion", out var motion) && motion.ValueKind == JsonValueKind.True)
            {
                settings = settings with { ReduceMotion = true };
            }

            return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
            or InvalidOperationException or NotSupportedException or SecurityException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Written beside the old file and then swapped in, so a half written file is never read.</summary>
    public bool Save(UserSettings settings)
    {
        if (_keep || (Occupied() && Read() is null))
        {
            return false;
        }

        var temporary = FilePath + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(
                new { language = settings.Language, theme = settings.Theme, reduceMotion = settings.ReduceMotion }));
            File.Move(temporary, FilePath, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException
            or SecurityException or ArgumentException)
        {
            RemoveOwn(temporary);
            return false;
        }
    }

    private static void RemoveOwn(string temporary)
    {
        try
        {
            File.Delete(temporary);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // A leftover of our own is harmless.
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

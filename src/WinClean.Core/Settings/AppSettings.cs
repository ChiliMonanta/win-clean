using System.Text.Json;

namespace WinClean.Core.Settings;

public sealed class AppSettings
{
    /// <summary>Files changed within this many hours are kept when cleaning.</summary>
    public int MinAgeHours { get; set; } = 24;

    /// <summary>Selected categories. Null means each category's default is used.</summary>
    public List<string>? SelectedCategoryIds { get; set; }

    public string? LastAnalyzedPath { get; set; }

    public double WindowWidth { get; set; } = 1100;

    public double WindowHeight { get; set; } = 720;
}

/// <summary>Reads and saves settings as JSON. A broken or missing file gives the defaults.</summary>
public sealed class SettingsStore(string filePath)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string FilePath { get; } = filePath;

    public static SettingsStore CreateDefault() => new(Path.Combine(AppPaths.DataDirectory, "settings.json"));

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            if (settings.MinAgeHours < 0)
            {
                settings.MinAgeHours = 24;
            }

            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Write to a temporary file first so a crash does not leave a half-written file.
        var tempFile = FilePath + ".tmp";
        File.WriteAllText(tempFile, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(tempFile, FilePath, overwrite: true);
    }
}

using System.Text.Json;

namespace WinClean.Core.Settings;

public sealed class AppSettings
{
    /// <summary>Filer som ändrats inom så här många timmar lämnas kvar vid rensning.</summary>
    public int MinAgeHours { get; set; } = 24;

    /// <summary>Valda kategorier. Null betyder att kategoriernas standardval används.</summary>
    public List<string>? SelectedCategoryIds { get; set; }

    public string? LastAnalyzedPath { get; set; }

    public double WindowWidth { get; set; } = 1100;

    public double WindowHeight { get; set; } = 720;
}

/// <summary>Läser och sparar inställningar som JSON. En trasig eller saknad fil ger standardvärden.</summary>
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

        // Skriv till en temporär fil först så att en krasch inte lämnar en halv fil.
        var tempFile = FilePath + ".tmp";
        File.WriteAllText(tempFile, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(tempFile, FilePath, overwrite: true);
    }
}

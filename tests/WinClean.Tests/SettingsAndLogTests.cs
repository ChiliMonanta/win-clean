using System.Globalization;
using WinClean.Core;
using WinClean.Core.Cleanup;
using WinClean.Core.Settings;

namespace WinClean.Tests;

public class SettingsAndLogTests
{
    [Fact]
    public void Missing_settings_file_gives_defaults()
    {
        using var dir = new TestDirectory();

        var settings = new SettingsStore(dir.Combine("settings.json")).Load();

        Assert.Equal(24, settings.MinAgeHours);
        Assert.Null(settings.SelectedCategoryIds);
    }

    [Fact]
    public void Broken_settings_file_gives_defaults()
    {
        using var dir = new TestDirectory();
        var file = dir.Combine("settings.json");
        File.WriteAllText(file, "{ det här är inte json");

        var settings = new SettingsStore(file).Load();

        Assert.Equal(24, settings.MinAgeHours);
    }

    [Fact]
    public void Settings_round_trip()
    {
        using var dir = new TestDirectory();
        var store = new SettingsStore(dir.Combine("sub", "settings.json"));

        store.Save(new AppSettings
        {
            MinAgeHours = 48,
            SelectedCategoryIds = ["user-temp", "browser-edge"],
            LastAnalyzedPath = @"C:\",
        });
        var loaded = store.Load();

        Assert.Equal(48, loaded.MinAgeHours);
        Assert.Equal(new[] { "user-temp", "browser-edge" }, loaded.SelectedCategoryIds!);
        Assert.Equal(@"C:\", loaded.LastAnalyzedPath);
    }

    [Fact]
    public void Log_writes_one_line_per_real_cleanup_and_skips_dry_runs()
    {
        using var dir = new TestDirectory();
        var log = new CleanupLog(dir.Combine("logs"));
        var time = new DateTime(2026, 12, 3, 16, 30, 0);

        log.Write(new CleanupResult("user-temp", false, 12, 2048, 1, 2, 0, []), time);
        log.Write(new CleanupResult("user-temp", true, 99, 99, 0, 0, 0, []), time);

        var lines = File.ReadAllLines(dir.Combine("logs", "cleanup-2026-12.log"));
        var line = Assert.Single(lines);
        Assert.StartsWith("2026-12-03 16:30:00\tuser-temp\t12 filer\t2048 byte\t3", line);
    }

    [Theory]
    [InlineData(500, "500 B")]
    [InlineData(2_048, "2 KB")]
    [InlineData(5_242_880, "5,0 MB")]
    [InlineData(1_342_177_280, "1,25 GB")]
    public void Sizes_are_formatted_in_swedish(long bytes, string expected)
    {
        Assert.Equal(expected, SizeFormatter.Format(bytes, CultureInfo.GetCultureInfo("sv-SE")));
    }
}

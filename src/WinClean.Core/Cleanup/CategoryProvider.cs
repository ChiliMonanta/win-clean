namespace WinClean.Core.Cleanup;

/// <summary>Builds the list of temp categories for this computer.</summary>
public static class CategoryProvider
{
    public static IReadOnlyList<CleanupCategory> GetDefaultCategories()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        var categories = new List<CleanupCategory>
        {
            new("user-temp", "User temp", CategoryType.Files,
                [new CleanupTarget(Path.GetTempPath())]),

            new("windows-temp", "Windows temp", CategoryType.Files,
                [new CleanupTarget(Path.Combine(windows, "Temp"))],
                RequiresAdmin: true),

            // Updates that Windows has downloaded and installed. Files in use by a running download are
            // locked and skipped, and the age limit keeps anything Windows Update touched recently.
            new("windows-update", "Windows Update downloads", CategoryType.Files,
                [new CleanupTarget(Path.Combine(windows, "SoftwareDistribution", "Download"))],
                RequiresAdmin: true),

            new("crash-dumps", "Crash dumps", CategoryType.Files,
                [new CleanupTarget(Path.Combine(local, "CrashDumps"))]),

            new("error-reports", "Error reports", CategoryType.Files,
            [
                new CleanupTarget(Path.Combine(local, "Microsoft", "Windows", "WER")),
                new CleanupTarget(Path.Combine(programData, "Microsoft", "Windows", "WER")),
            ]),

            new("thumbnail-cache", "Thumbnail cache", CategoryType.Files,
                [new CleanupTarget(Path.Combine(local, "Microsoft", "Windows", "Explorer"), "thumbcache_*.db")],
                SelectedByDefault: false),
        };

        AddBrowser(categories, "browser-edge", "Edge cache", "msedge",
            BrowserProfileFinder.ChromiumCacheTargets(Path.Combine(local, "Microsoft", "Edge", "User Data")));

        AddBrowser(categories, "browser-chrome", "Chrome cache", "chrome",
            BrowserProfileFinder.ChromiumCacheTargets(Path.Combine(local, "Google", "Chrome", "User Data")));

        AddBrowser(categories, "browser-firefox", "Firefox cache", "firefox",
            BrowserProfileFinder.FirefoxCacheTargets(Path.Combine(local, "Mozilla", "Firefox", "Profiles")));

        categories.Add(new CleanupCategory("recycle-bin", "Recycle Bin", CategoryType.RecycleBin, [],
            SelectedByDefault: false));

        return categories;
    }

    private static void AddBrowser(
        List<CleanupCategory> categories, string id, string name, string processName, IReadOnlyList<CleanupTarget> targets)
    {
        if (targets.Count > 0)
        {
            categories.Add(new CleanupCategory(id, name, CategoryType.Files, targets, ProcessName: processName));
        }
    }
}

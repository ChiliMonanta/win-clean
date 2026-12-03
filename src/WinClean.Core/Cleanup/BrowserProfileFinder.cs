namespace WinClean.Core.Cleanup;

/// <summary>Hittar webbläsarprofiler och deras cachemappar. Rör aldrig cookies, historik eller lösenord.</summary>
public static class BrowserProfileFinder
{
    private static readonly string[] ChromiumCacheFolders =
    [
        Path.Combine("Cache", "Cache_Data"),
        "Code Cache",
        "GPUCache",
    ];

    /// <summary>Profiler i Edge/Chrome: varje undermapp i User Data som innehåller filen Preferences.</summary>
    public static IReadOnlyList<string> FindChromiumProfiles(string userDataDir)
    {
        try
        {
            if (!Directory.Exists(userDataDir))
            {
                return [];
            }

            return Directory.EnumerateDirectories(userDataDir)
                .Where(d => File.Exists(Path.Combine(d, "Preferences")))
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Profiler i Firefox: varje mapp under Profiles.</summary>
    public static IReadOnlyList<string> FindFirefoxProfiles(string profilesDir)
    {
        try
        {
            if (!Directory.Exists(profilesDir))
            {
                return [];
            }

            return Directory.EnumerateDirectories(profilesDir)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static IReadOnlyList<CleanupTarget> ChromiumCacheTargets(string userDataDir) =>
        FindChromiumProfiles(userDataDir)
            .SelectMany(profile => ChromiumCacheFolders.Select(folder => new CleanupTarget(Path.Combine(profile, folder))))
            .ToList();

    public static IReadOnlyList<CleanupTarget> FirefoxCacheTargets(string profilesDir) =>
        FindFirefoxProfiles(profilesDir)
            .Select(profile => new CleanupTarget(Path.Combine(profile, "cache2")))
            .ToList();
}

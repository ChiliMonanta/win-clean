namespace WinClean.Core.Cleanup;

/// <summary>Finds browser profiles and their cache folders. Never touches cookies, history or passwords.</summary>
public static class BrowserProfileFinder
{
    private static readonly string[] ChromiumCacheFolders =
    [
        Path.Combine("Cache", "Cache_Data"),
        "Code Cache",
        "GPUCache",
    ];

    /// <summary>Edge/Chrome profiles: every subfolder of User Data that contains a Preferences file.</summary>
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

    /// <summary>Firefox profiles: every folder under Profiles.</summary>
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

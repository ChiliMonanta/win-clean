using WinClean.Core.Cleanup;

namespace WinClean.Tests;

public class BrowserProfileFinderTests
{
    [Fact]
    public void Chromium_profiles_are_folders_with_a_preferences_file()
    {
        using var dir = new TestDirectory();
        dir.CreateFile(Path.Combine("User Data", "Default", "Preferences"), 1);
        dir.CreateFile(Path.Combine("User Data", "Profile 1", "Preferences"), 1);
        Directory.CreateDirectory(dir.Combine("User Data", "ShaderCache"));

        var profiles = BrowserProfileFinder.FindChromiumProfiles(dir.Combine("User Data"));

        Assert.Equal(new[] { "Default", "Profile 1" }, profiles.Select(p => Path.GetFileName(p)));
    }

    [Fact]
    public void Chromium_targets_cover_cache_folders_only()
    {
        using var dir = new TestDirectory();
        dir.CreateFile(Path.Combine("User Data", "Default", "Preferences"), 1);

        var targets = BrowserProfileFinder.ChromiumCacheTargets(dir.Combine("User Data"));

        Assert.Equal(3, targets.Count);
        Assert.Contains(targets, t => t.Root.EndsWith(Path.Combine("Cache", "Cache_Data")));
        Assert.Contains(targets, t => t.Root.EndsWith("Code Cache"));
        Assert.Contains(targets, t => t.Root.EndsWith("GPUCache"));
        Assert.DoesNotContain(targets, t => t.Root.Contains("Cookies") || t.Root.Contains("Login Data"));
    }

    [Fact]
    public void Firefox_targets_point_to_cache2()
    {
        using var dir = new TestDirectory();
        Directory.CreateDirectory(dir.Combine("Profiles", "abc123.default-release"));

        var targets = BrowserProfileFinder.FirefoxCacheTargets(dir.Combine("Profiles"));

        var target = Assert.Single(targets);
        Assert.EndsWith(Path.Combine("abc123.default-release", "cache2"), target.Root);
    }

    [Fact]
    public void Missing_browser_gives_no_profiles()
    {
        Assert.Empty(BrowserProfileFinder.FindChromiumProfiles(@"Z:\does\not\exist"));
        Assert.Empty(BrowserProfileFinder.FindFirefoxProfiles(@"Z:\does\not\exist"));
    }
}

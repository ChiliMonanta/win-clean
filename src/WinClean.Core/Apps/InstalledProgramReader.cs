using System.Globalization;
using Microsoft.Win32;

namespace WinClean.Core.Apps;

/// <summary>A registry location to read Uninstall entries from.</summary>
public sealed record UninstallSource(RegistryHive Hive, RegistryView View, string KeyPath, InstallScope Scope);

/// <summary>Reads installed programs from the Uninstall keys in the registry, like Windows' own app list.</summary>
public sealed class InstalledProgramReader(IReadOnlyList<UninstallSource> sources)
{
    public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>64-bit and 32-bit programs for all users, and programs for the current user.</summary>
    public static InstalledProgramReader CreateDefault() => new(
    [
        new UninstallSource(RegistryHive.LocalMachine, RegistryView.Registry64, UninstallKeyPath, InstallScope.AllUsers),
        new UninstallSource(RegistryHive.LocalMachine, RegistryView.Registry32, UninstallKeyPath, InstallScope.AllUsers),
        new UninstallSource(RegistryHive.CurrentUser, RegistryView.Registry64, UninstallKeyPath, InstallScope.CurrentUser),
    ]);

    public IReadOnlyList<InstalledProgram> Read()
    {
        var programs = new List<InstalledProgram>();
        foreach (var source in sources)
        {
            ReadSource(source, programs);
        }

        // The same program can appear in several views; keep the first one by name and version.
        return programs
            .GroupBy(p => (p.Name.ToUpperInvariant(), p.Version.ToUpperInvariant()))
            .Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static void ReadSource(UninstallSource source, List<InstalledProgram> programs)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(source.Hive, source.View);
            using var uninstall = baseKey.OpenSubKey(source.KeyPath);
            if (uninstall is null)
            {
                return;
            }

            foreach (var name in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var key = uninstall.OpenSubKey(name);
                    if (key is not null && ToProgram(name, key, source.Scope) is { } program)
                    {
                        programs.Add(program);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    // One unreadable entry should not hide the rest.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // The whole key could not be read; return what we have.
        }
    }

    private static InstalledProgram? ToProgram(string id, RegistryKey key, InstallScope scope)
    {
        var name = GetString(key, "DisplayName");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        // Hidden components, updates and child entries are not shown in Windows' own list either.
        if (GetInt(key, "SystemComponent") == 1
            || !string.IsNullOrEmpty(GetString(key, "ParentKeyName"))
            || GetString(key, "ReleaseType") is "Update" or "Hotfix" or "Security Update")
        {
            return null;
        }

        var sizeKb = GetInt(key, "EstimatedSize");
        var uninstall = GetString(key, "UninstallString");
        var location = GetString(key, "InstallLocation")?.Trim().Trim('"');

        return new InstalledProgram(
            Id: id,
            Name: name.Trim(),
            Publisher: GetString(key, "Publisher")?.Trim() ?? string.Empty,
            Version: GetString(key, "DisplayVersion")?.Trim() ?? string.Empty,
            SizeBytes: sizeKb is > 0 ? sizeKb.Value * 1024L : null,
            InstallDate: ParseInstallDate(GetString(key, "InstallDate")),
            InstallLocation: string.IsNullOrWhiteSpace(location) ? null : location,
            UninstallCommand: string.IsNullOrWhiteSpace(uninstall) ? null : uninstall.Trim(),
            Scope: scope);
    }

    /// <summary>InstallDate is usually written as yyyyMMdd.</summary>
    public static DateOnly? ParseInstallDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateOnly.TryParseExact(value.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    private static string? GetString(RegistryKey key, string name) => key.GetValue(name) switch
    {
        string s => s,
        null => null,
        var other => other.ToString(),
    };

    private static int? GetInt(RegistryKey key, string name) => key.GetValue(name) switch
    {
        int i => i,
        long l => (int)Math.Clamp(l, int.MinValue, int.MaxValue),
        string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) => i,
        _ => null,
    };
}

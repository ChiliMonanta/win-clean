using WinClean.Core.Safety;

namespace WinClean.Core.Apps;

/// <summary>Finds which installed program a folder belongs to.</summary>
public static class ProgramMatcher
{
    /// <summary>
    /// First by InstallLocation: the folder is the install folder, inside it, or contains it.
    /// Then by name: the folder name matches the program name or publisher.
    /// Returns null when nothing matches.
    /// </summary>
    public static InstalledProgram? FindForFolder(string folderPath, IEnumerable<InstalledProgram> programs)
    {
        var list = programs as IReadOnlyCollection<InstalledProgram> ?? programs.ToList();

        string folder;
        try
        {
            folder = PathUtil.Normalize(folderPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        // The folder is the install folder or inside it: pick the most specific install folder.
        var byLocation = list
            .Where(p => p.InstallLocation is not null && IsSafeLocation(p.InstallLocation) && PathUtil.IsUnderOrEqual(folder, p.InstallLocation))
            .OrderByDescending(p => p.InstallLocation!.Length)
            .FirstOrDefault();
        if (byLocation is not null)
        {
            return byLocation;
        }

        // The folder contains exactly one program's install folder (e.g. a publisher folder with one product).
        var inside = list
            .Where(p => p.InstallLocation is not null && IsSafeLocation(p.InstallLocation) && PathUtil.IsStrictlyUnder(p.InstallLocation, folder))
            .ToList();
        if (inside.Count == 1)
        {
            return inside[0];
        }

        var folderKey = Key(Path.GetFileName(folder));
        if (folderKey.Length < 3)
        {
            return null;
        }

        return list.FirstOrDefault(p => Key(p.Name) == folderKey)
            ?? list.FirstOrDefault(p => Key(p.Name).StartsWith(folderKey, StringComparison.Ordinal))
            ?? list.FirstOrDefault(p => Key(p.Publisher) == folderKey);
    }

    /// <summary>Letters and digits only, lower case, so "Notepad++" and "notepad" compare well.</summary>
    private static string Key(string text) =>
        new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Some programs report a drive root or a system folder as install location; ignore those.</summary>
    private static bool IsSafeLocation(string location)
    {
        try
        {
            var full = PathUtil.Normalize(location);
            var root = Path.GetPathRoot(full);
            return root is not null
                && !string.Equals(Path.TrimEndingDirectorySeparator(root), full, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(root, full, StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(full) is not null
                && !string.Equals(full, PathUtil.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)), StringComparison.OrdinalIgnoreCase)
                && !string.Equals(full, PathUtil.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)), StringComparison.OrdinalIgnoreCase)
                && !string.Equals(full, PathUtil.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}

namespace WinClean.Core.Safety;

/// <summary>
/// Rules for when the user moves something to the Recycle Bin from the disk analysis.
/// System folders and programs should be uninstalled or left alone, not deleted by hand.
/// </summary>
public sealed class RecycleGuard
{
    private readonly string[] _neverInside;
    private readonly string[] _notItself;

    /// <param name="neverInside">Nothing in or below these folders may be removed (e.g. Windows, Program Files).</param>
    /// <param name="notItself">The folders themselves may not be removed, but their contents may (e.g. Documents).</param>
    public RecycleGuard(IEnumerable<string> neverInside, IEnumerable<string> notItself)
    {
        _neverInside = Clean(neverInside);
        _notItself = Clean(notItself);
    }

    public static RecycleGuard CreateDefault()
    {
        static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

        return new RecycleGuard(
            neverInside:
            [
                Folder(Environment.SpecialFolder.Windows),
                Folder(Environment.SpecialFolder.ProgramFiles),
                Folder(Environment.SpecialFolder.ProgramFilesX86),
                Folder(Environment.SpecialFolder.CommonApplicationData),
            ],
            notItself:
            [
                Folder(Environment.SpecialFolder.UserProfile),
                Folder(Environment.SpecialFolder.ApplicationData),
                Folder(Environment.SpecialFolder.LocalApplicationData),
                Folder(Environment.SpecialFolder.MyDocuments),
                Folder(Environment.SpecialFolder.Desktop),
                Folder(Environment.SpecialFolder.MyPictures),
                Folder(Environment.SpecialFolder.MyMusic),
                Folder(Environment.SpecialFolder.MyVideos),
                Environment.GetEnvironmentVariable("OneDrive") ?? string.Empty,
                Path.Combine(Path.GetPathRoot(Folder(Environment.SpecialFolder.Windows)) ?? @"C:\", "Users"),
            ]);
    }

    public bool CanRecycle(string path, out string reason)
    {
        string full;
        try
        {
            full = PathUtil.Normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            reason = "Invalid path";
            return false;
        }

        if (string.Equals(Path.GetPathRoot(full), full, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? string.Empty), full, StringComparison.OrdinalIgnoreCase))
        {
            reason = "A whole drive cannot be removed.";
            return false;
        }

        foreach (var root in _neverInside)
        {
            if (PathUtil.IsUnderOrEqual(full, root))
            {
                reason = $"This is inside {root}. Uninstall the program instead of deleting files by hand.";
                return false;
            }
        }

        foreach (var root in _notItself)
        {
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            {
                reason = "This is a system folder. You can remove what is inside it, but not the folder itself.";
                return false;
            }
        }

        reason = string.Empty;
        return true;
    }

    private static string[] Clean(IEnumerable<string> roots) =>
        roots
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(PathUtil.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
}

namespace WinClean.Core.Safety;

/// <summary>
/// Sista spärren innan något tas bort. Allt som raderas måste passera <see cref="CanDelete"/>.
/// Reglerna går inte att stänga av från gränssnittet.
/// </summary>
public sealed class SafetyGuard
{
    private readonly string[] _allowedRoots;
    private readonly string[] _protectedRoots;

    public SafetyGuard(IEnumerable<string> allowedRoots, IEnumerable<string> protectedRoots)
    {
        _allowedRoots = Clean(allowedRoots);
        _protectedRoots = Clean(protectedRoots);
    }

    public IReadOnlyList<string> AllowedRoots => _allowedRoots;

    public IReadOnlyList<string> ProtectedRoots => _protectedRoots;

    /// <summary>Platser som aldrig får röras, om inte en godkänd plats ligger djupare inuti dem (t.ex. C:\Windows\Temp).</summary>
    public static IReadOnlyList<string> DefaultProtectedRoots()
    {
        var list = new List<string>();

        void Add(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                list.Add(path);
            }
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
        Add(Environment.GetEnvironmentVariable("OneDrive"));
        return list;
    }

    public bool CanDelete(string path) => CanDelete(path, out _);

    public bool CanDelete(string path, out string reason)
    {
        string full;
        try
        {
            full = PathUtil.Normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            reason = "Ogiltig sökväg";
            return false;
        }

        // Den mest specifika godkända platsen som innehåller sökvägen.
        string? bestAllowed = null;
        foreach (var allowed in _allowedRoots)
        {
            if (PathUtil.IsStrictlyUnder(full, allowed) && (bestAllowed is null || allowed.Length > bestAllowed.Length))
            {
                bestAllowed = allowed;
            }
        }

        if (bestAllowed is null)
        {
            reason = "Utanför godkända platser";
            return false;
        }

        // Ett skydd som är minst lika specifikt som den godkända platsen vinner.
        foreach (var protectedRoot in _protectedRoots)
        {
            if (PathUtil.IsUnderOrEqual(full, protectedRoot) && protectedRoot.Length >= bestAllowed.Length)
            {
                reason = $"Skyddad plats: {protectedRoot}";
                return false;
            }
        }

        if (IsReparsePoint(full) || HasReparsePointBetween(full, bestAllowed))
        {
            reason = "Sökvägen går via en länk eller junction";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static bool HasReparsePointBetween(string fullPath, string allowedRoot)
    {
        var dir = Path.GetDirectoryName(fullPath);
        while (dir is not null && PathUtil.IsStrictlyUnder(dir, allowedRoot))
        {
            if (IsReparsePoint(dir))
            {
                return true;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return false;
    }

    private static string[] Clean(IEnumerable<string> roots) =>
        roots
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(PathUtil.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
}

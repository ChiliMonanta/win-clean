namespace WinClean.Core.Safety;

/// <summary>Helpers for comparing paths safely.</summary>
public static class PathUtil
{
    /// <summary>Makes the path absolute, resolves "..", and removes trailing separators (except for a drive root).</summary>
    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        return Path.TrimEndingDirectorySeparator(full);
    }

    /// <summary>True if <paramref name="path"/> is inside <paramref name="root"/>, but not the root itself.</summary>
    public static bool IsStrictlyUnder(string path, string root)
    {
        var p = Normalize(path);
        var r = Normalize(root);
        if (p.Length <= r.Length)
        {
            return false;
        }

        var prefix = r.EndsWith(Path.DirectorySeparatorChar) ? r : r + Path.DirectorySeparatorChar;
        return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True if <paramref name="path"/> is <paramref name="root"/> or inside it.</summary>
    public static bool IsUnderOrEqual(string path, string root) =>
        string.Equals(Normalize(path), Normalize(root), StringComparison.OrdinalIgnoreCase)
        || IsStrictlyUnder(path, root);
}

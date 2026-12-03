namespace WinClean.Core.Safety;

/// <summary>Hjälpmetoder för att jämföra sökvägar på ett säkert sätt.</summary>
public static class PathUtil
{
    /// <summary>Gör sökvägen absolut, löser upp "..", och tar bort avslutande snedstreck (utom för enhetsroten).</summary>
    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        return Path.TrimEndingDirectorySeparator(full);
    }

    /// <summary>Sant om <paramref name="path"/> ligger inuti <paramref name="root"/>, men inte är roten själv.</summary>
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

    /// <summary>Sant om <paramref name="path"/> är <paramref name="root"/> eller ligger inuti den.</summary>
    public static bool IsUnderOrEqual(string path, string root) =>
        string.Equals(Normalize(path), Normalize(root), StringComparison.OrdinalIgnoreCase)
        || IsStrictlyUnder(path, root);
}

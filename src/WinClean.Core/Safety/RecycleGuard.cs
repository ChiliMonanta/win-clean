namespace WinClean.Core.Safety;

/// <summary>
/// Regler för när användaren själv flyttar något till papperskorgen från diskanalysen.
/// Systemmappar och program ska avinstalleras eller lämnas i fred, inte raderas för hand.
/// </summary>
public sealed class RecycleGuard
{
    private readonly string[] _neverInside;
    private readonly string[] _notItself;

    /// <param name="neverInside">Inget i eller under dessa mappar får tas bort (t.ex. Windows, Program Files).</param>
    /// <param name="notItself">Mapparna själva får inte tas bort, men det som ligger i dem får (t.ex. Dokument).</param>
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
            reason = "Ogiltig sökväg";
            return false;
        }

        if (string.Equals(Path.GetPathRoot(full), full, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? string.Empty), full, StringComparison.OrdinalIgnoreCase))
        {
            reason = "En hel enhet kan inte tas bort.";
            return false;
        }

        foreach (var root in _neverInside)
        {
            if (PathUtil.IsUnderOrEqual(full, root))
            {
                reason = $"Ligger i {root}. Avinstallera programmet i stället för att ta bort filer för hand.";
                return false;
            }
        }

        foreach (var root in _notItself)
        {
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            {
                reason = "Det här är en systemmapp. Du kan ta bort det som ligger i den, men inte mappen själv.";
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

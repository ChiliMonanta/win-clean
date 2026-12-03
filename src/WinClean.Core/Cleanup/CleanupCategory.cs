namespace WinClean.Core.Cleanup;

public enum CategoryType
{
    /// <summary>Filer och mappar under en eller flera rotmappar.</summary>
    Files,

    /// <summary>Papperskorgen, hanteras via Windows Shell-API.</summary>
    RecycleBin,
}

/// <summary>
/// En rotmapp som ska rensas. Bara poster direkt under roten som matchar
/// <see cref="SearchPattern"/> räknas; matchande mappar rensas rekursivt.
/// Roten själv tas aldrig bort.
/// </summary>
public sealed record CleanupTarget(string Root, string SearchPattern = "*");

public sealed record CleanupCategory(
    string Id,
    string Name,
    CategoryType Type,
    IReadOnlyList<CleanupTarget> Targets,
    bool RequiresAdmin = false,
    bool SelectedByDefault = true,
    string? ProcessName = null)
{
    /// <summary>Sant om kategorin har något att titta på på den här datorn.</summary>
    public bool IsAvailable => Type == CategoryType.RecycleBin || Targets.Any(t => Directory.Exists(t.Root));
}

namespace WinClean.Core.Cleanup;

public enum CategoryType
{
    /// <summary>Files and folders under one or more root folders.</summary>
    Files,

    /// <summary>The Recycle Bin, handled through the Windows Shell API.</summary>
    RecycleBin,
}

/// <summary>
/// A root folder to clean. Only entries directly under the root that match
/// <see cref="SearchPattern"/> count; matching folders are cleaned recursively.
/// The root itself is never removed.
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
    /// <summary>True if the category has anything to look at on this computer.</summary>
    public bool IsAvailable => Type == CategoryType.RecycleBin || Targets.Any(t => Directory.Exists(t.Root));
}

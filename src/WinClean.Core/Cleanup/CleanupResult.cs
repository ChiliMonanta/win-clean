namespace WinClean.Core.Cleanup;

/// <summary>Options for a cleanup.</summary>
/// <param name="MinAge">Files changed within this time are kept.</param>
/// <param name="DryRun">Dry run: show what would be removed without removing anything.</param>
public sealed record CleanupOptions(TimeSpan MinAge, bool DryRun = false)
{
    public static CleanupOptions Default { get; } = new(TimeSpan.FromHours(24));
}

/// <summary>Size of what can be cleaned in a category.</summary>
public sealed record CategorySize(string CategoryId, long Bytes, long Files);

/// <summary>
/// Result of a cleanup. In a dry run, <see cref="FilesDeleted"/> and
/// <see cref="BytesFreed"/> mean what <em>would</em> be removed.
/// </summary>
public sealed record CleanupResult(
    string CategoryId,
    bool DryRun,
    long FilesDeleted,
    long BytesFreed,
    long SkippedTooNew,
    long SkippedLocked,
    long SkippedProtected,
    IReadOnlyList<string> PlannedFiles)
{
    public long SkippedTotal => SkippedTooNew + SkippedLocked + SkippedProtected;
}

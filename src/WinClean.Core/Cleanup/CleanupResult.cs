namespace WinClean.Core.Cleanup;

/// <summary>Inställningar för en rensning.</summary>
/// <param name="MinAge">Filer som ändrats inom denna tid lämnas kvar.</param>
/// <param name="DryRun">Torrkörning: visa vad som skulle tas bort utan att ta bort något.</param>
public sealed record CleanupOptions(TimeSpan MinAge, bool DryRun = false)
{
    public static CleanupOptions Default { get; } = new(TimeSpan.FromHours(24));
}

/// <summary>Storlek på det som går att rensa i en kategori.</summary>
public sealed record CategorySize(string CategoryId, long Bytes, long Files);

/// <summary>
/// Resultat av en rensning. Vid torrkörning betyder <see cref="FilesDeleted"/> och
/// <see cref="BytesFreed"/> vad som <em>skulle</em> tas bort.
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

using System.Globalization;

namespace WinClean.Core.Cleanup;

/// <summary>One line per cleaned category, one log file per month.</summary>
public sealed class CleanupLog(string directory)
{
    public string Directory { get; } = directory;

    public static CleanupLog CreateDefault() => new(AppPaths.LogDirectory);

    public void Write(CleanupResult result, DateTime? timestamp = null)
    {
        if (result.DryRun)
        {
            return;
        }

        var time = timestamp ?? DateTime.Now;
        System.IO.Directory.CreateDirectory(Directory);
        var file = Path.Combine(Directory, $"cleanup-{time:yyyy-MM}.log");
        var line = string.Create(CultureInfo.InvariantCulture,
            $"{time:yyyy-MM-dd HH:mm:ss}\t{result.CategoryId}\t{result.FilesDeleted} files\t{result.BytesFreed} bytes\t{result.SkippedTotal} skipped");
        File.AppendAllLines(file, [line]);
    }
}

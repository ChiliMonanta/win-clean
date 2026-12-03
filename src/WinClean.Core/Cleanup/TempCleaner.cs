using WinClean.Core.IO;
using WinClean.Core.Safety;

namespace WinClean.Core.Cleanup;

/// <summary>Measures and cleans temp categories. Every deletion is checked by <see cref="SafetyGuard"/>.</summary>
public sealed class TempCleaner
{
    private const int MaxPlannedFiles = 10_000;

    private readonly SafetyGuard _guard;
    private readonly IRecycleBin _recycleBin;

    public TempCleaner(SafetyGuard guard, IRecycleBin? recycleBin = null)
    {
        _guard = guard;
        _recycleBin = recycleBin ?? new WindowsRecycleBin();
    }

    /// <summary>A cleaner where only the categories' own root folders are allowed and the default protections apply.</summary>
    public static TempCleaner CreateDefault(IEnumerable<CleanupCategory> categories)
    {
        var allowedRoots = categories.SelectMany(c => c.Targets).Select(t => t.Root);
        return new TempCleaner(new SafetyGuard(allowedRoots, SafetyGuard.DefaultProtectedRoots()));
    }

    public Task<CategorySize> MeasureAsync(CleanupCategory category, CancellationToken ct = default) =>
        Task.Run(() => Measure(category, ct), ct);

    public Task<CleanupResult> CleanAsync(CleanupCategory category, CleanupOptions options, CancellationToken ct = default) =>
        Task.Run(() => Clean(category, options, ct), ct);

    public CategorySize Measure(CleanupCategory category, CancellationToken ct = default)
    {
        if (category.Type == CategoryType.RecycleBin)
        {
            var (bytes, items) = _recycleBin.Query();
            return new CategorySize(category.Id, bytes, items);
        }

        long totalBytes = 0;
        long totalFiles = 0;
        foreach (var target in category.Targets)
        {
            var root = new DirectoryInfo(target.Root);
            if (!root.Exists)
            {
                continue;
            }

            foreach (var entry in FileSystemWalk.SafeList(root, target.SearchPattern))
            {
                ct.ThrowIfCancellationRequested();
                switch (entry)
                {
                    case FileInfo file:
                        totalBytes += FileSystemWalk.SafeLength(file);
                        totalFiles++;
                        break;
                    case DirectoryInfo dir when !FileSystemWalk.IsReparsePoint(dir):
                        var (bytes, files) = FileSystemWalk.Sum(dir, ct);
                        totalBytes += bytes;
                        totalFiles += files;
                        break;
                }
            }
        }

        return new CategorySize(category.Id, totalBytes, totalFiles);
    }

    public CleanupResult Clean(CleanupCategory category, CleanupOptions options, CancellationToken ct = default)
    {
        var run = new Run(_guard, options, DateTime.UtcNow - options.MinAge, ct);

        if (category.Type == CategoryType.RecycleBin)
        {
            var (bytes, items) = _recycleBin.Query();
            if (!options.DryRun)
            {
                _recycleBin.Empty();
            }

            return new CleanupResult(category.Id, options.DryRun, items, bytes, 0, 0, 0, []);
        }

        foreach (var target in category.Targets)
        {
            var root = new DirectoryInfo(target.Root);
            if (!root.Exists)
            {
                continue;
            }

            foreach (var entry in FileSystemWalk.SafeList(root, target.SearchPattern))
            {
                switch (entry)
                {
                    case FileInfo file:
                        run.ProcessFile(file);
                        break;
                    case DirectoryInfo dir when !FileSystemWalk.IsReparsePoint(dir):
                        run.ProcessDirectory(dir);
                        break;
                }
            }
        }

        return run.ToResult(category.Id);
    }

    /// <summary>State for a single cleanup.</summary>
    private sealed class Run(SafetyGuard guard, CleanupOptions options, DateTime cutoffUtc, CancellationToken ct)
    {
        private readonly List<string> _planned = [];
        private long _deleted;
        private long _bytes;
        private long _tooNew;
        private long _locked;
        private long _protected;

        public void ProcessFile(FileInfo file)
        {
            ct.ThrowIfCancellationRequested();

            DateTime lastWrite;
            try
            {
                lastWrite = file.LastWriteTimeUtc;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _locked++;
                return;
            }

            if (lastWrite > cutoffUtc)
            {
                _tooNew++;
                return;
            }

            if (!guard.CanDelete(file.FullName))
            {
                _protected++;
                return;
            }

            var length = FileSystemWalk.SafeLength(file);

            if (options.DryRun)
            {
                if (_planned.Count < MaxPlannedFiles)
                {
                    _planned.Add(file.FullName);
                }

                _deleted++;
                _bytes += length;
                return;
            }

            try
            {
                if (file.IsReadOnly)
                {
                    file.IsReadOnly = false;
                }

                file.Delete();
                _deleted++;
                _bytes += length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The file is used by another program or we lack permission.
                _locked++;
            }
        }

        public void ProcessDirectory(DirectoryInfo dir)
        {
            ct.ThrowIfCancellationRequested();

            foreach (var entry in FileSystemWalk.SafeList(dir))
            {
                switch (entry)
                {
                    case FileInfo file:
                        ProcessFile(file);
                        break;
                    case DirectoryInfo sub when !FileSystemWalk.IsReparsePoint(sub):
                        ProcessDirectory(sub);
                        break;
                }
            }

            if (options.DryRun || !guard.CanDelete(dir.FullName))
            {
                return;
            }

            // Only remove the folder if it has become empty.
            try
            {
                if (!dir.EnumerateFileSystemInfos("*", FileSystemWalk.Options).Any())
                {
                    dir.Delete(recursive: false);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The folder is in use or no longer empty; leave it.
            }
        }

        public CleanupResult ToResult(string categoryId) =>
            new(categoryId, options.DryRun, _deleted, _bytes, _tooNew, _locked, _protected, _planned);
    }
}

using System.Diagnostics;
using WinClean.Core.IO;
using WinClean.Core.Safety;

namespace WinClean.Core.Analysis;

public sealed record FileEntry(string FullPath, long Size, DateTime LastWriteUtc);

public sealed record ScanProgress(long FilesScanned, long BytesScanned, string CurrentFolder);

public sealed record DiskScanResult(FolderNode Root, IReadOnlyList<FileEntry> LargestFiles, TimeSpan Duration);

/// <summary>En mapp i skanningsträdet. Barnen är sorterade efter storlek, störst först.</summary>
public sealed class FolderNode
{
    public FolderNode(string name, string fullPath)
    {
        Name = name;
        FullPath = fullPath;
    }

    public string Name { get; }

    public string FullPath { get; }

    /// <summary>Total storlek inklusive alla undermappar.</summary>
    public long Size { get; internal set; }

    /// <summary>Totalt antal filer inklusive alla undermappar.</summary>
    public long FileCount { get; internal set; }

    /// <summary>Storlek på filer som ligger direkt i mappen.</summary>
    public long LooseFilesSize { get; internal set; }

    public long LooseFileCount { get; internal set; }

    /// <summary>Senaste ändring för någon fil i mappen eller dess undermappar.</summary>
    public DateTime LastWriteUtc { get; internal set; }

    /// <summary>Sant om mappen (eller delar av den) inte gick att läsa.</summary>
    public bool IsAccessDenied { get; internal set; }

    public List<FolderNode> Children { get; } = [];

    /// <summary>Mappen ovanför, eller null för roten i skanningen.</summary>
    public FolderNode? Parent { get; internal set; }

    /// <summary>Hittar mappen med given sökväg i trädet, eller null.</summary>
    public FolderNode? FindFolder(string fullPath)
    {
        if (string.Equals(PathUtil.Normalize(fullPath), PathUtil.Normalize(FullPath), StringComparison.OrdinalIgnoreCase))
        {
            return this;
        }

        foreach (var child in Children)
        {
            if (PathUtil.IsUnderOrEqual(fullPath, child.FullPath))
            {
                return child.FindFolder(fullPath);
            }
        }

        return null;
    }

    /// <summary>Tar bort en undermapp ur trädet (t.ex. efter att den flyttats till papperskorgen).</summary>
    public bool RemoveChild(FolderNode child)
    {
        if (!Children.Remove(child))
        {
            return false;
        }

        child.Parent = null;
        Subtract(child.Size, child.FileCount);
        return true;
    }

    /// <summary>Räknar bort en fil som låg direkt i den här mappen.</summary>
    public void RemoveLooseFile(long size)
    {
        LooseFilesSize = Math.Max(0, LooseFilesSize - size);
        LooseFileCount = Math.Max(0, LooseFileCount - 1);
        Subtract(size, 1);
    }

    private void Subtract(long size, long files)
    {
        for (var node = this; node is not null; node = node.Parent)
        {
            node.Size = Math.Max(0, node.Size - size);
            node.FileCount = Math.Max(0, node.FileCount - files);
        }
    }
}

/// <summary>Räknar ut storlek per mapp. Följer aldrig länkar eller junctions.</summary>
public sealed class DiskScanner
{
    public int LargestFilesCount { get; init; } = 50;

    /// <summary>Hur ofta förlopp rapporteras, i antal filer.</summary>
    public int ProgressInterval { get; init; } = 5_000;

    public async Task<DiskScanResult> ScanAsync(
        string path, IProgress<ScanProgress>? progress = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var stopwatch = Stopwatch.StartNew();
        var rootDir = new DirectoryInfo(path);
        if (!rootDir.Exists)
        {
            throw new DirectoryNotFoundException($"Hittar inte mappen: {path}");
        }

        var state = new ScanState(LargestFilesCount, ProgressInterval, progress);
        var root = new FolderNode(rootDir.Name.Length > 0 ? rootDir.Name : rootDir.FullName, rootDir.FullName);
        var subdirs = ScanFilesInto(rootDir, root, state);

        // Toppnivåns mappar skannas parallellt, resten av trädet sekventiellt per gren.
        var children = new FolderNode[subdirs.Count];
        var parallel = new ParallelOptions
        {
            CancellationToken = ct,
            MaxDegreeOfParallelism = Environment.ProcessorCount,
        };

        await Parallel.ForEachAsync(Enumerable.Range(0, subdirs.Count), parallel, (i, token) =>
        {
            children[i] = ScanRecursive(subdirs[i], state, token);
            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        foreach (var child in children)
        {
            child.Parent = root;
            root.Children.Add(child);
        }

        Complete(root);
        state.ReportNow(root.FullPath);

        return new DiskScanResult(root, state.TakeLargest(), stopwatch.Elapsed);
    }

    private static FolderNode ScanRecursive(DirectoryInfo dir, ScanState state, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var node = new FolderNode(dir.Name, dir.FullName);
        foreach (var sub in ScanFilesInto(dir, node, state))
        {
            var child = ScanRecursive(sub, state, ct);
            child.Parent = node;
            node.Children.Add(child);
        }

        Complete(node);
        return node;
    }

    /// <summary>Räknar filerna direkt i mappen och returnerar undermapparna.</summary>
    private static List<DirectoryInfo> ScanFilesInto(DirectoryInfo dir, FolderNode node, ScanState state)
    {
        var subdirs = new List<DirectoryInfo>();
        try
        {
            foreach (var entry in dir.EnumerateFileSystemInfos("*", FileSystemWalk.Options))
            {
                switch (entry)
                {
                    case FileInfo file:
                        long length;
                        DateTime lastWrite;
                        try
                        {
                            length = file.Length;
                            lastWrite = file.LastWriteTimeUtc;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            continue;
                        }

                        node.LooseFilesSize += length;
                        node.LooseFileCount++;
                        if (lastWrite > node.LastWriteUtc)
                        {
                            node.LastWriteUtc = lastWrite;
                        }

                        state.AddFile(file.FullName, length, lastWrite, dir.FullName);
                        break;

                    case DirectoryInfo sub when !FileSystemWalk.IsReparsePoint(sub):
                        subdirs.Add(sub);
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            node.IsAccessDenied = true;
        }

        return subdirs;
    }

    /// <summary>Summerar barnen in i mappen och sorterar dem, störst först.</summary>
    private static void Complete(FolderNode node)
    {
        long size = node.LooseFilesSize;
        long files = node.LooseFileCount;
        var lastWrite = node.LastWriteUtc;

        foreach (var child in node.Children)
        {
            size += child.Size;
            files += child.FileCount;
            if (child.LastWriteUtc > lastWrite)
            {
                lastWrite = child.LastWriteUtc;
            }
        }

        node.Size = size;
        node.FileCount = files;
        node.LastWriteUtc = lastWrite;
        node.Children.Sort((a, b) => b.Size.CompareTo(a.Size));
    }

    private sealed class ScanState(int largestCount, int progressInterval, IProgress<ScanProgress>? progress)
    {
        private readonly object _lock = new();
        private readonly PriorityQueue<FileEntry, long> _largest = new();
        private long _smallestKept;
        private long _files;
        private long _bytes;

        public void AddFile(string fullPath, long length, DateTime lastWriteUtc, string folder)
        {
            var files = Interlocked.Increment(ref _files);
            var bytes = Interlocked.Add(ref _bytes, length);

            if (largestCount > 0 && length > Volatile.Read(ref _smallestKept))
            {
                lock (_lock)
                {
                    var entry = new FileEntry(fullPath, length, lastWriteUtc);
                    if (_largest.Count < largestCount)
                    {
                        _largest.Enqueue(entry, length);
                    }
                    else if (length > _largest.Peek().Size)
                    {
                        _largest.EnqueueDequeue(entry, length);
                    }

                    if (_largest.Count >= largestCount)
                    {
                        Volatile.Write(ref _smallestKept, _largest.Peek().Size);
                    }
                }
            }

            if (progress is not null && progressInterval > 0 && files % progressInterval == 0)
            {
                progress.Report(new ScanProgress(files, bytes, folder));
            }
        }

        public void ReportNow(string folder) =>
            progress?.Report(new ScanProgress(Interlocked.Read(ref _files), Interlocked.Read(ref _bytes), folder));

        public IReadOnlyList<FileEntry> TakeLargest()
        {
            lock (_lock)
            {
                return _largest.UnorderedItems
                    .Select(x => x.Element)
                    .OrderByDescending(f => f.Size)
                    .ToList();
            }
        }
    }
}

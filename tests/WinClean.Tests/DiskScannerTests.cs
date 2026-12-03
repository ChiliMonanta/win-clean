using WinClean.Core.Analysis;

namespace WinClean.Tests;

public class DiskScannerTests
{
    private static TestDirectory CreateTree()
    {
        var dir = new TestDirectory();
        dir.CreateFile("loose.bin", 10);
        dir.CreateFile(Path.Combine("a", "one.bin"), 1_000);
        dir.CreateFile(Path.Combine("a", "b", "two.bin"), 3_000);
        dir.CreateFile(Path.Combine("c", "three.bin"), 500);
        Directory.CreateDirectory(dir.Combine("empty"));
        return dir;
    }

    [Fact]
    public async Task Sums_sizes_through_the_tree()
    {
        using var dir = CreateTree();

        var result = await new DiskScanner().ScanAsync(dir.Path);

        Assert.Equal(4_510, result.Root.Size);
        Assert.Equal(4, result.Root.FileCount);
        Assert.Equal(10, result.Root.LooseFilesSize);

        var a = result.Root.Children.Single(c => c.Name == "a");
        Assert.Equal(4_000, a.Size);
        Assert.Equal(1_000, a.LooseFilesSize);
        Assert.Equal(3_000, a.Children.Single().Size);
    }

    [Fact]
    public async Task Children_are_sorted_largest_first()
    {
        using var dir = CreateTree();

        var result = await new DiskScanner().ScanAsync(dir.Path);

        Assert.Equal(new[] { "a", "c", "empty" }, result.Root.Children.Select(c => c.Name));
    }

    [Fact]
    public async Task Lists_largest_files_in_order()
    {
        using var dir = CreateTree();

        var result = await new DiskScanner { LargestFilesCount = 2 }.ScanAsync(dir.Path);

        Assert.Equal(2, result.LargestFiles.Count);
        Assert.EndsWith("two.bin", result.LargestFiles[0].FullPath);
        Assert.EndsWith("one.bin", result.LargestFiles[1].FullPath);
    }

    [Fact]
    public async Task Reports_progress()
    {
        using var dir = CreateTree();
        var reports = new List<ScanProgress>();
        var progress = new SynchronousProgress<ScanProgress>(reports.Add);

        await new DiskScanner { ProgressInterval = 1 }.ScanAsync(dir.Path, progress);

        Assert.NotEmpty(reports);
        Assert.Equal(4, reports.Max(r => r.FilesScanned));
    }

    [Fact]
    public async Task Cancelled_scan_throws()
    {
        using var dir = CreateTree();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new DiskScanner().ScanAsync(dir.Path, ct: cts.Token));
    }

    [Fact]
    public async Task Missing_folder_throws()
    {
        var missing = Path.Combine(Path.GetTempPath(), "WinCleanTests", Guid.NewGuid().ToString("N"));

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => new DiskScanner().ScanAsync(missing));
    }

    /// <summary>Progress&lt;T&gt; postar till trådpoolen; den här anropar direkt så att testet blir förutsägbart.</summary>
    private sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
    {
        private readonly object _lock = new();

        public void Report(T value)
        {
            lock (_lock)
            {
                handler(value);
            }
        }
    }
}

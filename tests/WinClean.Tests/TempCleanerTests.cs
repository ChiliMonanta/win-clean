using WinClean.Core.Cleanup;
using WinClean.Core.Safety;

namespace WinClean.Tests;

public class TempCleanerTests
{
    private static readonly TimeSpan Old = TimeSpan.FromDays(3);
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(5);

    private static (TempCleaner Cleaner, CleanupCategory Category) Setup(
        TestDirectory dir, string pattern = "*", FakeRecycleBin? recycleBin = null)
    {
        var root = dir.Combine("temp");
        Directory.CreateDirectory(root);
        var category = new CleanupCategory("test", "Test", CategoryType.Files, [new CleanupTarget(root, pattern)]);
        var guard = new SafetyGuard([root], []);
        return (new TempCleaner(guard, recycleBin ?? new FakeRecycleBin()), category);
    }

    [Fact]
    public void Deletes_old_files_and_keeps_new_ones()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir);
        var oldFile = dir.CreateFile(Path.Combine("temp", "old.tmp"), 100, Old);
        var newFile = dir.CreateFile(Path.Combine("temp", "new.tmp"), 50, Fresh);

        var result = cleaner.Clean(category, CleanupOptions.Default);

        Assert.False(File.Exists(oldFile));
        Assert.True(File.Exists(newFile));
        Assert.Equal(1, result.FilesDeleted);
        Assert.Equal(100, result.BytesFreed);
        Assert.Equal(1, result.SkippedTooNew);
    }

    [Fact]
    public void Min_age_zero_deletes_everything()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir);
        dir.CreateFile(Path.Combine("temp", "new.tmp"), 50, Fresh);

        var result = cleaner.Clean(category, new CleanupOptions(TimeSpan.Zero));

        Assert.Equal(1, result.FilesDeleted);
    }

    [Fact]
    public void Dry_run_deletes_nothing_but_reports_what_would_go()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir);
        var file = dir.CreateFile(Path.Combine("temp", "sub", "old.tmp"), 200, Old);

        var result = cleaner.Clean(category, CleanupOptions.Default with { DryRun = true });

        Assert.True(File.Exists(file));
        Assert.True(result.DryRun);
        Assert.Equal(1, result.FilesDeleted);
        Assert.Equal(200, result.BytesFreed);
        Assert.Contains(file, result.PlannedFiles);
    }

    [Fact]
    public void Removes_folders_that_become_empty_but_keeps_root()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir);
        dir.CreateFile(Path.Combine("temp", "empty-after", "a.tmp"), 10, Old);
        dir.CreateFile(Path.Combine("temp", "keep", "b.tmp"), 10, Fresh);

        cleaner.Clean(category, CleanupOptions.Default);

        Assert.False(Directory.Exists(dir.Combine("temp", "empty-after")));
        Assert.True(Directory.Exists(dir.Combine("temp", "keep")));
        Assert.True(Directory.Exists(dir.Combine("temp")));
    }

    [Fact]
    public void Respects_search_pattern()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir, "thumbcache_*.db");
        var thumb = dir.CreateFile(Path.Combine("temp", "thumbcache_256.db"), 10, Old);
        var other = dir.CreateFile(Path.Combine("temp", "iconcache_256.db"), 10, Old);

        cleaner.Clean(category, CleanupOptions.Default);

        Assert.False(File.Exists(thumb));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void Never_touches_files_outside_the_target()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir);
        var outside = dir.CreateFile(Path.Combine("documents", "cv.docx"), 10, Old);
        dir.CreateFile(Path.Combine("temp", "a.tmp"), 10, Old);

        cleaner.Clean(category, CleanupOptions.Default);

        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void Skips_locked_files()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir);
        var locked = dir.CreateFile(Path.Combine("temp", "locked.tmp"), 10, Old);

        CleanupResult result;
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = cleaner.Clean(category, CleanupOptions.Default);
        }

        Assert.True(File.Exists(locked));
        Assert.Equal(1, result.SkippedLocked);
        Assert.Equal(0, result.FilesDeleted);
    }

    [Fact]
    public void Deletes_read_only_files()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir);
        var file = dir.CreateFile(Path.Combine("temp", "ro.tmp"), 10, Old);
        File.SetAttributes(file, FileAttributes.ReadOnly);

        cleaner.Clean(category, CleanupOptions.Default);

        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Skips_files_the_guard_protects()
    {
        using var dir = new TestDirectory();
        var root = dir.Combine("temp");
        var category = new CleanupCategory("test", "Test", CategoryType.Files, [new CleanupTarget(root)]);
        var guard = new SafetyGuard([root], [dir.Combine("temp", "keep")]);
        var cleaner = new TempCleaner(guard, new FakeRecycleBin());
        var kept = dir.CreateFile(Path.Combine("temp", "keep", "x.tmp"), 10, Old);

        var result = cleaner.Clean(category, CleanupOptions.Default);

        Assert.True(File.Exists(kept));
        Assert.Equal(1, result.SkippedProtected);
    }

    [Fact]
    public void Measure_counts_size_and_files()
    {
        using var dir = new TestDirectory();
        var (cleaner, category) = Setup(dir);
        dir.CreateFile(Path.Combine("temp", "a.tmp"), 100, Old);
        dir.CreateFile(Path.Combine("temp", "sub", "b.tmp"), 300, Fresh);

        var size = cleaner.Measure(category);

        Assert.Equal(400, size.Bytes);
        Assert.Equal(2, size.Files);
    }

    [Fact]
    public void Missing_target_folder_is_ignored()
    {
        var category = new CleanupCategory("missing", "Saknas", CategoryType.Files,
            [new CleanupTarget(Path.Combine(Path.GetTempPath(), "WinCleanTests", Guid.NewGuid().ToString("N")))]);
        var cleaner = new TempCleaner(new SafetyGuard([], []), new FakeRecycleBin());

        var result = cleaner.Clean(category, CleanupOptions.Default);

        Assert.Equal(0, result.FilesDeleted);
        Assert.False(category.IsAvailable);
    }

    [Fact]
    public void Recycle_bin_is_emptied_unless_dry_run()
    {
        var bin = new FakeRecycleBin { Bytes = 5_000, Items = 3 };
        var category = new CleanupCategory("recycle-bin", "Papperskorgen", CategoryType.RecycleBin, []);
        var cleaner = new TempCleaner(new SafetyGuard([], []), bin);

        var dry = cleaner.Clean(category, CleanupOptions.Default with { DryRun = true });
        Assert.False(bin.Emptied);
        Assert.Equal(5_000, dry.BytesFreed);

        var real = cleaner.Clean(category, CleanupOptions.Default);
        Assert.True(bin.Emptied);
        Assert.Equal(3, real.FilesDeleted);
    }

    private sealed class FakeRecycleBin : IRecycleBin
    {
        public long Bytes { get; set; }

        public long Items { get; set; }

        public bool Emptied { get; private set; }

        public (long Bytes, long Items) Query() => (Bytes, Items);

        public void Empty() => Emptied = true;
    }
}

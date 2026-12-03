using WinClean.Core.Analysis;
using WinClean.Core.Safety;

namespace WinClean.Tests;

public class AnalysisTreeTests
{
    private static TestDirectory CreateTree()
    {
        var dir = new TestDirectory();
        dir.CreateFile("loose.bin", 10);
        dir.CreateFile(Path.Combine("a", "one.bin"), 1_000);
        dir.CreateFile(Path.Combine("a", "b", "two.bin"), 3_000);
        dir.CreateFile(Path.Combine("c", "three.bin"), 500);
        return dir;
    }

    [Fact]
    public async Task Nodes_know_their_parent()
    {
        using var dir = CreateTree();
        var root = (await new DiskScanner().ScanAsync(dir.Path)).Root;

        var a = root.Children.Single(c => c.Name == "a");
        var b = a.Children.Single();

        Assert.Null(root.Parent);
        Assert.Same(root, a.Parent);
        Assert.Same(a, b.Parent);
    }

    [Fact]
    public async Task Find_folder_walks_the_tree()
    {
        using var dir = CreateTree();
        var root = (await new DiskScanner().ScanAsync(dir.Path)).Root;

        Assert.Same(root, root.FindFolder(dir.Path));
        Assert.Equal("b", root.FindFolder(dir.Combine("a", "b"))?.Name);
        Assert.Null(root.FindFolder(dir.Combine("missing")));
    }

    [Fact]
    public async Task Removing_a_folder_updates_sizes_up_the_chain()
    {
        using var dir = CreateTree();
        var root = (await new DiskScanner().ScanAsync(dir.Path)).Root;
        var a = root.Children.Single(c => c.Name == "a");
        var b = a.Children.Single();

        Assert.True(a.RemoveChild(b));

        Assert.Empty(a.Children);
        Assert.Equal(1_000, a.Size);
        Assert.Equal(1, a.FileCount);
        Assert.Equal(1_510, root.Size);
        Assert.Equal(3, root.FileCount);
    }

    [Fact]
    public async Task Removing_a_loose_file_updates_sizes_up_the_chain()
    {
        using var dir = CreateTree();
        var root = (await new DiskScanner().ScanAsync(dir.Path)).Root;
        var a = root.Children.Single(c => c.Name == "a");

        a.RemoveLooseFile(1_000);

        Assert.Equal(0, a.LooseFilesSize);
        Assert.Equal(3_000, a.Size);
        Assert.Equal(3_510, root.Size);
    }

    [Fact]
    public void Recycle_guard_blocks_drive_roots_and_system_folders()
    {
        using var dir = new TestDirectory();
        var guard = new RecycleGuard(
            neverInside: [dir.Combine("Windows")],
            notItself: [dir.Combine("Users", "me")]);

        Assert.False(guard.CanRecycle(Path.GetPathRoot(dir.Path)!, out _));
        Assert.False(guard.CanRecycle(dir.Combine("Windows"), out _));
        Assert.False(guard.CanRecycle(dir.Combine("Windows", "System32", "drivers"), out _));
        Assert.False(guard.CanRecycle(dir.Combine("Users", "me"), out _));
        Assert.True(guard.CanRecycle(dir.Combine("Users", "me", "Downloads", "big.iso"), out _));
        Assert.True(guard.CanRecycle(dir.Combine("Games"), out _));
    }

    [Fact]
    public void Default_recycle_guard_blocks_windows_and_program_files()
    {
        var guard = RecycleGuard.CreateDefault();

        Assert.False(guard.CanRecycle(Environment.GetFolderPath(Environment.SpecialFolder.Windows), out _));
        Assert.False(guard.CanRecycle(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Some App"), out _));
        Assert.False(guard.CanRecycle(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), out _));
    }

    [Fact]
    public void Recycle_bin_mover_moves_a_file_away()
    {
        using var dir = new TestDirectory();
        var file = dir.CreateFile("to-recycle.txt", 10);

        var moved = new WinClean.Core.IO.ShellRecycleBinMover().MoveToRecycleBin(file);

        Assert.True(moved);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Drive_list_contains_the_system_drive()
    {
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory)!;

        var drives = DriveList.GetDrives();

        Assert.Contains(drives, d => string.Equals(d.RootPath, systemRoot, StringComparison.OrdinalIgnoreCase));
        Assert.All(drives, d => Assert.InRange(d.UsedShare, 0, 1));
    }
}

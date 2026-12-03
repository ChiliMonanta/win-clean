using WinClean.Core.Safety;

namespace WinClean.Tests;

public class SafetyGuardTests
{
    [Fact]
    public void Allows_file_inside_allowed_root()
    {
        using var dir = new TestDirectory();
        var guard = new SafetyGuard([dir.Combine("temp")], []);

        Assert.True(guard.CanDelete(dir.Combine("temp", "a.tmp")));
        Assert.True(guard.CanDelete(dir.Combine("temp", "sub", "b.tmp")));
    }

    [Fact]
    public void Denies_the_allowed_root_itself()
    {
        using var dir = new TestDirectory();
        var guard = new SafetyGuard([dir.Combine("temp")], []);

        Assert.False(guard.CanDelete(dir.Combine("temp")));
    }

    [Fact]
    public void Denies_path_outside_allowed_roots()
    {
        using var dir = new TestDirectory();
        var guard = new SafetyGuard([dir.Combine("temp")], []);

        Assert.False(guard.CanDelete(dir.Combine("documents", "cv.docx"), out var reason));
        Assert.Equal("Outside allowed locations", reason);
    }

    [Fact]
    public void Denies_sibling_folder_with_same_prefix()
    {
        using var dir = new TestDirectory();
        var guard = new SafetyGuard([dir.Combine("Temp")], []);

        Assert.False(guard.CanDelete(dir.Combine("TempX", "file.txt")));
    }

    [Fact]
    public void Denies_parent_traversal_out_of_allowed_root()
    {
        using var dir = new TestDirectory();
        var guard = new SafetyGuard([dir.Combine("temp")], []);

        Assert.False(guard.CanDelete(dir.Combine("temp", "..", "documents", "cv.docx")));
    }

    [Fact]
    public void Protected_root_inside_allowed_root_wins()
    {
        using var dir = new TestDirectory();
        var guard = new SafetyGuard([dir.Combine("a")], [dir.Combine("a", "keep")]);

        Assert.False(guard.CanDelete(dir.Combine("a", "keep", "f.txt")));
        Assert.True(guard.CanDelete(dir.Combine("a", "other", "f.txt")));
    }

    [Fact]
    public void More_specific_allowed_root_inside_protected_root_is_allowed()
    {
        // Like C:\Windows\Temp inside the protected C:\Windows.
        using var dir = new TestDirectory();
        var guard = new SafetyGuard([dir.Combine("windows", "temp")], [dir.Combine("windows")]);

        Assert.True(guard.CanDelete(dir.Combine("windows", "temp", "x.tmp")));
        Assert.False(guard.CanDelete(dir.Combine("windows", "system32", "kernel32.dll")));
    }

    [Fact]
    public void Path_comparison_ignores_case()
    {
        using var dir = new TestDirectory();
        var guard = new SafetyGuard([dir.Combine("Temp")], []);

        Assert.True(guard.CanDelete(dir.Combine("TEMP", "a.tmp")));
    }

    [Fact]
    public void Default_protected_roots_include_windows_and_documents()
    {
        var roots = SafetyGuard.DefaultProtectedRoots();

        Assert.Contains(Environment.GetFolderPath(Environment.SpecialFolder.Windows), roots);
        Assert.Contains(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), roots);
    }
}

namespace WinClean.Core.Repair;

public enum RepairStepKind
{
    /// <summary>chkdsk /scan: looks for file system errors while Windows runs. Read-only.</summary>
    CheckDisk,

    /// <summary>DISM /RestoreHealth: repairs the component store that sfc takes its spare files from.</summary>
    RestoreHealth,

    /// <summary>sfc /scannow: checks and repairs protected system files.</summary>
    CheckSystemFiles,

    /// <summary>chkdsk /spotfix: fixes the errors chkdsk /scan found. On the system drive it runs at the next restart.</summary>
    FixDisk,

    /// <summary>DISM /StartComponentCleanup: removes old versions of Windows components to free space.</summary>
    CleanupComponents,
}

/// <summary>A Windows repair command. Only the fixed commands in <see cref="RepairSteps"/> are ever run elevated.</summary>
/// <param name="AnswerYes">Answer "Y" when the command asks a yes/no question (chkdsk asks to schedule a check at restart).</param>
public sealed record RepairStep(
    RepairStepKind Kind,
    string Id,
    string Name,
    string Description,
    string FileName,
    string Arguments,
    bool AnswerYes = false)
{
    /// <summary>The command as a user would type it.</summary>
    public string CommandText => $"{Path.GetFileNameWithoutExtension(FileName)} {Arguments}";
}

public static class RepairSteps
{
    /// <summary>The system drive without a backslash, e.g. "C:".</summary>
    public static string SystemDrive { get; } =
        (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\").TrimEnd('\\');

    public static RepairStep CheckDisk { get; } = new(
        RepairStepKind.CheckDisk,
        "check-disk",
        "Check the disk",
        "Looks for file system errors on the system drive while Windows runs. Changes nothing. Takes a few minutes.",
        SystemTool("chkdsk.exe"),
        $"{SystemDrive} /scan");

    public static RepairStep RestoreHealth { get; } = new(
        RepairStepKind.RestoreHealth,
        "restore-health",
        "Repair the Windows image",
        "Checks the store of Windows components and downloads fresh copies of damaged files from Windows Update. " +
        "Needs an internet connection and can take 10–30 minutes.",
        SystemTool("dism.exe"),
        "/Online /Cleanup-Image /RestoreHealth");

    public static RepairStep CheckSystemFiles { get; } = new(
        RepairStepKind.CheckSystemFiles,
        "system-files",
        "Check system files",
        "Checks the protected Windows files and replaces damaged ones. Run it after the Windows image is repaired. " +
        "Takes 5–15 minutes.",
        SystemTool("sfc.exe"),
        "/scannow");

    public static RepairStep FixDisk { get; } = new(
        RepairStepKind.FixDisk,
        "fix-disk",
        "Fix the disk at restart",
        "Fixes the errors that the disk check found. The system drive is in use, so the fix runs the next time Windows starts.",
        SystemTool("chkdsk.exe"),
        $"{SystemDrive} /spotfix",
        AnswerYes: true);

    public static RepairStep CleanupComponents { get; } = new(
        RepairStepKind.CleanupComponents,
        "cleanup-components",
        "Clean up old Windows components",
        "Removes old versions of Windows components that newer updates have replaced. Installed updates stay, " +
        "and the newest ones can still be uninstalled. Can take 5–30 minutes.",
        SystemTool("dism.exe"),
        "/Online /Cleanup-Image /StartComponentCleanup");

    /// <summary>The normal order: disk first, then the image, then the files that are restored from the image.</summary>
    public static IReadOnlyList<RepairStep> Standard { get; } = [CheckDisk, RestoreHealth, CheckSystemFiles];

    public static IReadOnlyList<RepairStep> All { get; } =
        [CheckDisk, RestoreHealth, CheckSystemFiles, FixDisk, CleanupComponents];

    public static RepairStep? FindById(string id) =>
        All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    public static RepairStep Get(RepairStepKind kind) => All.First(s => s.Kind == kind);

    /// <summary>Puts steps in the order they should run, without duplicates.</summary>
    public static IReadOnlyList<RepairStep> InRunOrder(IEnumerable<RepairStep> steps) =>
        steps.DistinctBy(s => s.Kind).OrderBy(s => s.Kind).ToList();

    // Full path, so an elevated process never picks up a program with the same name from PATH or the current folder.
    private static string SystemTool(string fileName) => Path.Combine(Environment.SystemDirectory, fileName);
}

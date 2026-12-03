using CommunityToolkit.Mvvm.Input;
using WinClean.Core;
using WinClean.Core.Analysis;

namespace WinClean.App.ViewModels;

/// <summary>A drive on the start page of the disk analysis.</summary>
public sealed class DriveItemViewModel(DriveSummary drive)
{
    public DriveSummary Drive { get; } = drive;

    public string Title => $"{Drive.Label} ({Drive.RootPath.TrimEnd('\\')})";

    public string UsageText =>
        $"{SizeFormatter.Format(Drive.FreeBytes)} free of {SizeFormatter.Format(Drive.TotalBytes)}";

    public double UsedPercent => Drive.UsedShare * 100;
}

/// <summary>A row in the folder list: a subfolder, or the files directly in the folder.</summary>
public sealed partial class FolderEntryViewModel
{
    private readonly DiskAnalysisViewModel _owner;

    public FolderEntryViewModel(DiskAnalysisViewModel owner, FolderNode parent, FolderNode? folder, long parentSize)
    {
        _owner = owner;
        Parent = parent;
        Folder = folder;

        var size = folder?.Size ?? parent.LooseFilesSize;
        var files = folder?.FileCount ?? parent.LooseFileCount;
        var lastWrite = folder?.LastWriteUtc;

        Name = folder?.Name ?? "(files directly in this folder)";
        Size = size;
        SizeText = SizeFormatter.Format(size);
        SharePercent = parentSize > 0 ? (double)size / parentSize * 100 : 0;
        ShareText = (SharePercent / 100).ToString("P1", SizeFormatter.Culture);
        FilesText = files.ToString("N0", SizeFormatter.Culture);
        LastWriteText = lastWrite is { } t && t > DateTime.MinValue ? t.ToLocalTime().ToString("yyyy-MM-dd", SizeFormatter.Culture) : string.Empty;
        Note = folder?.IsAccessDenied == true ? "Partly unreadable" : string.Empty;
    }

    public FolderNode Parent { get; }

    /// <summary>Null for the row with loose files.</summary>
    public FolderNode? Folder { get; }

    public bool IsFolder => Folder is not null;

    public string Name { get; }

    public long Size { get; }

    public string SizeText { get; }

    public double SharePercent { get; }

    public string ShareText { get; }

    public string FilesText { get; }

    public string LastWriteText { get; }

    public string Note { get; }

    public bool HasNote => Note.Length > 0;

    /// <summary>The path the context menu uses: the folder itself, or the folder the row is in.</summary>
    public string Path => Folder?.FullPath ?? Parent.FullPath;

    [RelayCommand]
    private void Open() => _owner.Enter(this);

    [RelayCommand]
    private void OpenInExplorer() => _owner.OpenInExplorer(Path);

    [RelayCommand]
    private Task CopyPath() => _owner.CopyPathAsync(Path);

    [RelayCommand(CanExecute = nameof(IsFolder))]
    private Task MoveToRecycleBin() => _owner.RecycleFolderAsync(this);

    [RelayCommand(CanExecute = nameof(IsFolder))]
    private Task ShowProgram() => _owner.ShowProgramAsync(Path);
}

/// <summary>A row in the list of largest files.</summary>
public sealed partial class LargeFileViewModel(DiskAnalysisViewModel owner, FileEntry file)
{
    public FileEntry File { get; } = file;

    public string Name => System.IO.Path.GetFileName(File.FullPath);

    public string Folder => System.IO.Path.GetDirectoryName(File.FullPath) ?? string.Empty;

    public string SizeText => SizeFormatter.Format(File.Size);

    public string LastWriteText => File.LastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd", SizeFormatter.Culture);

    [RelayCommand]
    private void OpenInExplorer() => owner.OpenInExplorer(File.FullPath);

    [RelayCommand]
    private Task CopyPath() => owner.CopyPathAsync(File.FullPath);

    [RelayCommand]
    private Task MoveToRecycleBin() => owner.RecycleFileAsync(this);
}

using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using WinClean.Core;
using WinClean.Core.Analysis;

namespace WinClean.App.ViewModels;

/// <summary>En enhet på startsidan för diskanalysen.</summary>
public sealed class DriveItemViewModel(DriveSummary drive)
{
    public DriveSummary Drive { get; } = drive;

    public string Title => $"{Drive.Label} ({Drive.RootPath.TrimEnd('\\')})";

    public string UsageText =>
        $"{SizeFormatter.Format(Drive.FreeBytes)} ledigt av {SizeFormatter.Format(Drive.TotalBytes)}";

    public double UsedPercent => Drive.UsedShare * 100;
}

/// <summary>En rad i mapplistan: en undermapp, eller filerna som ligger direkt i mappen.</summary>
public sealed partial class FolderEntryViewModel
{
    private static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");
    private readonly DiskAnalysisViewModel _owner;

    public FolderEntryViewModel(DiskAnalysisViewModel owner, FolderNode parent, FolderNode? folder, long parentSize)
    {
        _owner = owner;
        Parent = parent;
        Folder = folder;

        var size = folder?.Size ?? parent.LooseFilesSize;
        var files = folder?.FileCount ?? parent.LooseFileCount;
        var lastWrite = folder?.LastWriteUtc;

        Name = folder?.Name ?? "(filer direkt i mappen)";
        Size = size;
        SizeText = SizeFormatter.Format(size);
        SharePercent = parentSize > 0 ? (double)size / parentSize * 100 : 0;
        ShareText = (SharePercent / 100).ToString("P1", Swedish);
        FilesText = files.ToString("N0", Swedish);
        LastWriteText = lastWrite is { } t && t > DateTime.MinValue ? t.ToLocalTime().ToString("yyyy-MM-dd", Swedish) : string.Empty;
        Note = folder?.IsAccessDenied == true ? "Delvis ej läsbar" : string.Empty;
    }

    public FolderNode Parent { get; }

    /// <summary>Null för raden med lösa filer.</summary>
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

    /// <summary>Sökvägen som högerklicksmenyn använder: mappen själv, eller mappen raden ligger i.</summary>
    public string Path => Folder?.FullPath ?? Parent.FullPath;

    [RelayCommand]
    private void Open() => _owner.Enter(this);

    [RelayCommand]
    private void OpenInExplorer() => _owner.OpenInExplorer(Path);

    [RelayCommand]
    private Task CopyPath() => _owner.CopyPathAsync(Path);

    [RelayCommand(CanExecute = nameof(IsFolder))]
    private Task MoveToRecycleBin() => _owner.RecycleFolderAsync(this);
}

/// <summary>En rad i listan över största filer.</summary>
public sealed partial class LargeFileViewModel(DiskAnalysisViewModel owner, FileEntry file)
{
    private static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");

    public FileEntry File { get; } = file;

    public string Name => System.IO.Path.GetFileName(File.FullPath);

    public string Folder => System.IO.Path.GetDirectoryName(File.FullPath) ?? string.Empty;

    public string SizeText => SizeFormatter.Format(File.Size);

    public string LastWriteText => File.LastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd", Swedish);

    [RelayCommand]
    private void OpenInExplorer() => owner.OpenInExplorer(File.FullPath);

    [RelayCommand]
    private Task CopyPath() => owner.CopyPathAsync(File.FullPath);

    [RelayCommand]
    private Task MoveToRecycleBin() => owner.RecycleFileAsync(this);
}

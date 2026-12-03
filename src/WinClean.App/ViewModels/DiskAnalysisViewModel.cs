using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinClean.App.Services;
using WinClean.Core;
using WinClean.Core.Analysis;
using WinClean.Core.Apps;
using WinClean.Core.IO;
using WinClean.Core.Safety;
using WinClean.Core.Settings;

namespace WinClean.App.ViewModels;

public partial class DiskAnalysisViewModel : PageViewModel
{
    private readonly IDialogService _dialogs;
    private readonly IAppEnvironment _environment;
    private readonly IRecycleBinMover _recycleBin;
    private readonly RecycleGuard _recycleGuard;
    private readonly AppSettings _settings;
    private readonly AppsViewModel _apps;
    private readonly NavigationService _navigation;
    private CancellationTokenSource? _cts;

    public DiskAnalysisViewModel(
        IDialogService dialogs,
        IAppEnvironment environment,
        IRecycleBinMover recycleBin,
        RecycleGuard recycleGuard,
        AppSettings settings,
        AppsViewModel apps,
        NavigationService navigation)
    {
        _apps = apps;
        _navigation = navigation;
        _dialogs = dialogs;
        _environment = environment;
        _recycleBin = recycleBin;
        _recycleGuard = recycleGuard;
        _settings = settings;
        RefreshDrives();
    }

    public override string Title => "Disk analysis";

    public ObservableCollection<DriveItemViewModel> Drives { get; } = [];

    public ObservableCollection<FolderEntryViewModel> Entries { get; } = [];

    public ObservableCollection<LargeFileViewModel> LargestFiles { get; } = [];

    /// <summary>The path from the scan root to the folder shown, for the breadcrumbs.</summary>
    public ObservableCollection<FolderNode> Breadcrumbs { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDrives))]
    [NotifyPropertyChangedFor(nameof(ShowResult))]
    [NotifyCanExecuteChangedFor(nameof(ScanDriveCommand))]
    [NotifyCanExecuteChangedFor(nameof(ScanFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(RescanCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _isScanning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDrives))]
    [NotifyPropertyChangedFor(nameof(ShowResult))]
    [NotifyCanExecuteChangedFor(nameof(RescanCommand))]
    private DiskScanResult? _result;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPath))]
    [NotifyPropertyChangedFor(nameof(CurrentSummary))]
    [NotifyCanExecuteChangedFor(nameof(UpCommand))]
    private FolderNode? _current;

    [ObservableProperty]
    private FolderEntryViewModel? _selectedEntry;

    [ObservableProperty]
    private string _progressText = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    public bool ShowDrives => !IsScanning && Result is null;

    public bool ShowResult => !IsScanning && Result is not null;

    public string CurrentPath => Current?.FullPath ?? string.Empty;

    public string CurrentSummary => Current is null
        ? string.Empty
        : $"{SizeFormatter.Format(Current.Size)} in {Current.FileCount.ToString("N0", SizeFormatter.Culture)} files";

    private bool CanScan() => !IsScanning;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task ScanDrive(DriveItemViewModel? drive) =>
        drive is null ? Task.CompletedTask : ScanAsync(drive.Drive.RootPath);

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanFolder()
    {
        var path = await _dialogs.PickFolderAsync("Choose a folder to analyze");
        if (path is not null)
        {
            await ScanAsync(path);
        }
    }

    private bool CanRescan() => !IsScanning && Result is not null;

    [RelayCommand(CanExecute = nameof(CanRescan))]
    private Task Rescan()
    {
        // Rescan the folder that is shown, not the whole root.
        var path = Current?.FullPath ?? Result?.Root.FullPath;
        return path is null ? Task.CompletedTask : ScanAsync(path);
    }

    [RelayCommand(CanExecute = nameof(IsScanning))]
    private void Cancel() => _cts?.Cancel();

    [RelayCommand]
    private void BackToDrives()
    {
        Result = null;
        Current = null;
        Entries.Clear();
        LargestFiles.Clear();
        Breadcrumbs.Clear();
        StatusText = string.Empty;
        RefreshDrives();
    }

    private bool CanGoUp() => Current?.Parent is not null;

    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private void Up()
    {
        if (Current?.Parent is { } parent)
        {
            Show(parent);
        }
    }

    [RelayCommand]
    private void GoTo(FolderNode? node)
    {
        if (node is not null)
        {
            Show(node);
        }
    }

    public async Task ScanAsync(string path)
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        IsScanning = true;
        StatusText = string.Empty;
        ProgressText = $"Starting to scan {path}...";

        var progress = new Progress<ScanProgress>(p =>
            ProgressText = $"{p.FilesScanned.ToString("N0", SizeFormatter.Culture)} files, {SizeFormatter.Format(p.BytesScanned)}\n{p.CurrentFolder}");

        try
        {
            var result = await new DiskScanner().ScanAsync(path, progress, _cts.Token);
            Result = result;
            _settings.LastAnalyzedPath = path;

            LargestFiles.Clear();
            foreach (var file in result.LargestFiles)
            {
                LargestFiles.Add(new LargeFileViewModel(this, file));
            }

            Show(result.Root);
            StatusText = $"Scanned {result.Root.FileCount.ToString("N0", SizeFormatter.Culture)} files in {result.Duration.TotalSeconds.ToString("0.0", SizeFormatter.Culture)} seconds.";
        }
        catch (OperationCanceledException)
        {
            StatusText = "The scan was cancelled.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = $"Could not scan {path}: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
            ProgressText = string.Empty;
        }
    }

    /// <summary>Opens a folder (double-click or Enter).</summary>
    public void Enter(FolderEntryViewModel? entry)
    {
        if (entry?.Folder is { } folder)
        {
            Show(folder);
        }
    }

    public void OpenInExplorer(string path) => _environment.OpenInExplorer(path);

    /// <summary>Finds the installed program a folder belongs to and shows it on the Apps page.</summary>
    public async Task ShowProgramAsync(string folderPath)
    {
        StatusText = "Looking for the program...";
        var programs = await _apps.GetProgramsAsync();
        var program = ProgramMatcher.FindForFolder(folderPath, programs);
        if (program is null)
        {
            StatusText = $"No installed program was found for {folderPath}. Use Open in File Explorer to look at it.";
            return;
        }

        StatusText = string.Empty;
        _navigation.ShowProgram(program);
    }

    public async Task CopyPathAsync(string path)
    {
        await _dialogs.CopyTextAsync(path);
        StatusText = $"Copied {path}";
    }

    public async Task RecycleFolderAsync(FolderEntryViewModel entry)
    {
        if (entry.Folder is not { } folder)
        {
            return;
        }

        if (await TryRecycleAsync(folder.FullPath, folder.Size, isFolder: true))
        {
            entry.Parent.RemoveChild(folder);
            RemoveLargestFilesUnder(folder.FullPath);
            Show(Current ?? entry.Parent);
        }
    }

    public async Task RecycleFileAsync(LargeFileViewModel file)
    {
        if (await TryRecycleAsync(file.File.FullPath, file.File.Size, isFolder: false))
        {
            var folder = Result?.Root.FindFolder(file.Folder);
            folder?.RemoveLooseFile(file.File.Size);
            LargestFiles.Remove(file);
            if (Current is not null)
            {
                Show(Current);
            }
        }
    }

    private async Task<bool> TryRecycleAsync(string path, long size, bool isFolder)
    {
        if (!_recycleGuard.CanRecycle(path, out var reason))
        {
            StatusText = reason;
            return false;
        }

        var what = isFolder ? "the folder" : "the file";
        var answer = await _dialogs.ConfirmAsync(
            "Move to Recycle Bin",
            $"Do you want to move {what}\n\n{path}\n\n({SizeFormatter.Format(size)}) to the Recycle Bin?\n\n" +
            "You can undo this by restoring it from the Recycle Bin. Programs should be uninstalled under Apps instead.",
            "Move to Recycle Bin");

        if (!answer.Confirmed)
        {
            return false;
        }

        var moved = await Task.Run(() => _recycleBin.MoveToRecycleBin(path));
        StatusText = moved
            ? $"Moved {path} to the Recycle Bin."
            : $"Could not move {path}. It may be locked by a program.";
        return moved;
    }

    private void RemoveLargestFilesUnder(string folderPath)
    {
        foreach (var file in LargestFiles.Where(f => PathUtil.IsStrictlyUnder(f.File.FullPath, folderPath)).ToList())
        {
            LargestFiles.Remove(file);
        }
    }

    private void Show(FolderNode node)
    {
        Current = node;
        SelectedEntry = null;

        Entries.Clear();
        foreach (var child in node.Children)
        {
            Entries.Add(new FolderEntryViewModel(this, node, child, node.Size));
        }

        if (node.LooseFileCount > 0)
        {
            var loose = new FolderEntryViewModel(this, node, null, node.Size);
            var index = 0;
            while (index < Entries.Count && Entries[index].Size >= loose.Size)
            {
                index++;
            }

            Entries.Insert(index, loose);
        }

        Breadcrumbs.Clear();
        for (var n = node; n is not null; n = n.Parent)
        {
            Breadcrumbs.Insert(0, n);
        }
    }

    private void RefreshDrives()
    {
        Drives.Clear();
        foreach (var drive in DriveList.GetDrives())
        {
            Drives.Add(new DriveItemViewModel(drive));
        }
    }
}

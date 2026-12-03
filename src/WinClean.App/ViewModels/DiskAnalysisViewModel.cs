using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinClean.App.Services;
using WinClean.Core;
using WinClean.Core.Analysis;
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
    private CancellationTokenSource? _cts;

    public DiskAnalysisViewModel(
        IDialogService dialogs,
        IAppEnvironment environment,
        IRecycleBinMover recycleBin,
        RecycleGuard recycleGuard,
        AppSettings settings)
    {
        _dialogs = dialogs;
        _environment = environment;
        _recycleBin = recycleBin;
        _recycleGuard = recycleGuard;
        _settings = settings;
        RefreshDrives();
    }

    public override string Title => "Diskanalys";

    public ObservableCollection<DriveItemViewModel> Drives { get; } = [];

    public ObservableCollection<FolderEntryViewModel> Entries { get; } = [];

    public ObservableCollection<LargeFileViewModel> LargestFiles { get; } = [];

    /// <summary>Vägen från skanningens rot till mappen som visas, för brödsmulorna.</summary>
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
        : $"{SizeFormatter.Format(Current.Size)} i {Current.FileCount:N0} filer";

    private bool CanScan() => !IsScanning;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task ScanDrive(DriveItemViewModel? drive) =>
        drive is null ? Task.CompletedTask : ScanAsync(drive.Drive.RootPath);

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanFolder()
    {
        var path = await _dialogs.PickFolderAsync("Välj mapp att analysera");
        if (path is not null)
        {
            await ScanAsync(path);
        }
    }

    private bool CanRescan() => !IsScanning && Result is not null;

    [RelayCommand(CanExecute = nameof(CanRescan))]
    private Task Rescan()
    {
        // Skanna om mappen som visas, inte hela roten.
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
        ProgressText = $"Startar skanning av {path}...";

        var progress = new Progress<ScanProgress>(p =>
            ProgressText = $"{p.FilesScanned:N0} filer, {SizeFormatter.Format(p.BytesScanned)}\n{p.CurrentFolder}");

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
            StatusText = $"Skannade {result.Root.FileCount:N0} filer på {result.Duration.TotalSeconds:0.0} sekunder.";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Skanningen avbröts.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = $"Kunde inte skanna {path}: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
            ProgressText = string.Empty;
        }
    }

    /// <summary>Går in i en mapp (dubbelklick eller Enter).</summary>
    public void Enter(FolderEntryViewModel? entry)
    {
        if (entry?.Folder is { } folder)
        {
            Show(folder);
        }
    }

    public void OpenInExplorer(string path) => _environment.OpenInExplorer(path);

    public async Task CopyPathAsync(string path)
    {
        await _dialogs.CopyTextAsync(path);
        StatusText = $"Kopierade {path}";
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

        var what = isFolder ? "mappen" : "filen";
        var answer = await _dialogs.ConfirmAsync(
            "Flytta till papperskorgen",
            $"Vill du flytta {what}\n\n{path}\n\n({SizeFormatter.Format(size)}) till papperskorgen?\n\n" +
            "Du kan ångra genom att återställa den från papperskorgen. Program ska avinstalleras under Appar i stället.",
            "Flytta till papperskorgen");

        if (!answer.Confirmed)
        {
            return false;
        }

        var moved = await Task.Run(() => _recycleBin.MoveToRecycleBin(path));
        StatusText = moved
            ? $"Flyttade {path} till papperskorgen."
            : $"Kunde inte flytta {path}. Den kan vara låst av ett program.";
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

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinClean.App.Services;
using WinClean.Core;
using WinClean.Core.Apps;

namespace WinClean.App.ViewModels;

public enum ProgramSort
{
    Size,
    Name,
    InstallDate,
}

/// <summary>A choice in the sort box.</summary>
public sealed record SortOption(ProgramSort Value, string Label);

public partial class AppsViewModel : PageViewModel
{
    private readonly InstalledProgramReader _reader;
    private readonly IDialogService _dialogs;
    private readonly IAppEnvironment _environment;
    private readonly WingetClient _winget;
    private IReadOnlyList<InstalledProgram> _all = [];
    private Task? _loading;

    public AppsViewModel(
        InstalledProgramReader reader, IDialogService dialogs, IAppEnvironment environment, WingetClient winget)
    {
        _reader = reader;
        _winget = winget;
        _dialogs = dialogs;
        _environment = environment;
        _selectedSort = SortOptions[0];
    }

    public override string Title => "Apps";

    public ObservableCollection<ProgramItemViewModel> Programs { get; } = [];

    public IReadOnlyList<SortOption> SortOptions { get; } =
    [
        new(ProgramSort.Size, "Largest first"),
        new(ProgramSort.Name, "Name"),
        new(ProgramSort.InstallDate, "Newest first"),
    ];

    [ObservableProperty]
    private string _filter = string.Empty;

    [ObservableProperty]
    private SortOption? _selectedSort;

    [ObservableProperty]
    private ProgramItemViewModel? _selectedProgram;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _summaryText = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>Programs that winget can update, after Check for updates.</summary>
    public ObservableCollection<UpdateItemViewModel> Updates { get; } = [];

    [ObservableProperty]
    private bool _showUpdates;

    [ObservableProperty]
    private string _updatesText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(UpdateAllCommand))]
    [NotifyPropertyChangedFor(nameof(CanUpdate))]
    private bool _isUpdating;

    public bool CanUpdate => !IsUpdating;

    partial void OnIsUpdatingChanged(bool value)
    {
        foreach (var item in Updates)
        {
            item.UpdateCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private async Task CheckForUpdates()
    {
        IsUpdating = true;
        StatusText = "Checking for updates with winget...";
        try
        {
            await LoadUpdatesAsync();
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private bool CanUpdateAll => !IsUpdating && Updates.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUpdateAll))]
    private async Task UpdateAll()
    {
        var answer = await _dialogs.ConfirmAsync(
            "Update all programs",
            $"winget will update {Updates.Count} programs:\n\n" +
            string.Join("\n", Updates.Take(15).Select(u => $"•  {u.Name}  ({u.VersionText})")) +
            (Updates.Count > 15 ? $"\n•  ... and {Updates.Count - 15} more" : string.Empty) +
            "\n\nClose the programs first. The installers run without asking, but some may ask for administrator rights.",
            "Update all");
        if (!answer.Confirmed)
        {
            return;
        }

        await RunUpdateAsync("all programs", progress => _winget.UpgradeAllAsync(progress));
    }

    [RelayCommand]
    private void HideUpdates() => ShowUpdates = false;

    public Task UpdateAsync(UpdateItemViewModel item) =>
        RunUpdateAsync(item.Name, progress => _winget.UpgradeAsync(item.Id, progress));

    private async Task RunUpdateAsync(string what, Func<Action<string>, Task<CommandResult>> run)
    {
        if (IsUpdating)
        {
            return;
        }

        IsUpdating = true;
        StatusText = $"Updating {what}...";
        IProgress<string> progress = new Progress<string>(line => StatusText = $"Updating {what}: {line}");
        try
        {
            var result = await run(progress.Report);
            StatusText = !result.Started
                ? WingetMissing
                : result.ExitCode == 0
                    ? $"Updated {what}."
                    : $"winget could not update {what} (error 0x{result.ExitCode:X8}).";
            var status = StatusText;
            await Refresh();
            await LoadUpdatesAsync();
            StatusText = status;
        }
        catch (Exception ex)
        {
            StatusText = $"Something went wrong: {ex.Message}";
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private const string WingetMissing =
        "winget was not found. It comes with App Installer from Microsoft Store.";

    private async Task LoadUpdatesAsync()
    {
        try
        {
            var result = await _winget.ListUpgradesAsync();
            if (!result.Found)
            {
                StatusText = WingetMissing;
                return;
            }

            Updates.Clear();
            foreach (var upgrade in result.Upgrades)
            {
                Updates.Add(new UpdateItemViewModel(this, upgrade));
            }

            UpdateAllCommand.NotifyCanExecuteChanged();
            ShowUpdates = true;
            UpdatesText = Updates.Count switch
            {
                0 when result.ExitCode != 0 => $"winget could not check for updates (error 0x{result.ExitCode:X8}).",
                0 => "Everything that winget knows about is up to date.",
                1 => "1 update available",
                var n => $"{n} updates available",
            };
            StatusText = string.Empty;
        }
        catch (Exception ex)
        {
            StatusText = $"Could not check for updates: {ex.Message}";
        }
    }

    /// <summary>All programs, loading them the first time.</summary>
    public async Task<IReadOnlyList<InstalledProgram>> GetProgramsAsync()
    {
        if (_all.Count == 0)
        {
            await EnsureLoadedAsync();
        }

        return _all;
    }

    /// <summary>Loads the list once; later calls wait for the same load.</summary>
    public Task EnsureLoadedAsync() => _loading ??= LoadAsync();

    /// <summary>Shows a specific program, clearing the filter so it is visible.</summary>
    public async Task SelectAsync(InstalledProgram program)
    {
        await EnsureLoadedAsync();
        Filter = string.Empty;
        SelectedProgram = Programs.FirstOrDefault(p => p.Program.Id == program.Id && p.Program.Name == program.Name);
    }

    partial void OnFilterChanged(string value) => ApplyFilter();

    partial void OnSelectedSortChanged(SortOption? value) => ApplyFilter();

    private bool CanRefresh() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task Refresh()
    {
        _loading = LoadAsync();
        return _loading;
    }

    [RelayCommand]
    private void OpenWindowsSettings() => _environment.OpenWindowsAppSettings();

    public void OpenInstallLocation(ProgramItemViewModel item)
    {
        if (item.Program.InstallLocation is { } location && Directory.Exists(location))
        {
            _environment.OpenInExplorer(location);
        }
        else
        {
            StatusText = $"{item.Program.Name} does not report an install folder.";
        }
    }

    public async Task UninstallAsync(ProgramItemViewModel item)
    {
        var program = item.Program;
        var command = UninstallCommand.Parse(program.UninstallCommand);
        if (command is null)
        {
            StatusText = $"{program.Name} cannot be uninstalled from here. Try Windows Settings.";
            return;
        }

        var answer = await _dialogs.ConfirmAsync(
            "Uninstall program",
            $"Do you want to uninstall\n\n{program.Name}" +
            (program.Publisher.Length > 0 ? $"\n{program.Publisher}" : string.Empty) +
            "\n\nThe program's own uninstaller will start. Windows may ask for administrator rights.",
            "Uninstall");

        if (!answer.Confirmed)
        {
            return;
        }

        StatusText = $"Waiting for the uninstaller of {program.Name}...";
        var started = await _environment.RunUninstallerAsync(command);
        if (!started)
        {
            StatusText = $"The uninstaller of {program.Name} could not be started.";
            return;
        }

        await Refresh();
        var stillThere = _all.Any(p => p.Id == program.Id && p.Name == program.Name);
        StatusText = stillThere
            ? $"{program.Name} is still installed. The uninstaller may still be running or was cancelled."
            : $"{program.Name} was uninstalled.";
    }

    private async Task LoadAsync()
    {
        IsBusy = true;
        StatusText = "Reading installed programs...";
        try
        {
            _all = await Task.Run(() => _reader.Read());
            ApplyFilter();
            StatusText = string.Empty;
        }
        catch (Exception ex)
        {
            StatusText = $"Could not read installed programs: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyFilter()
    {
        var selectedId = SelectedProgram?.Program.Id;
        var words = Filter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        IEnumerable<InstalledProgram> query = _all.Where(p => words.All(w =>
            p.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase)
            || p.Publisher.Contains(w, StringComparison.CurrentCultureIgnoreCase)));

        query = (SelectedSort?.Value ?? ProgramSort.Size) switch
        {
            ProgramSort.Name => query.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
            ProgramSort.InstallDate => query.OrderByDescending(p => p.InstallDate ?? DateOnly.MinValue),
            _ => query.OrderByDescending(p => p.SizeBytes ?? -1).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
        };

        var shown = query.ToList();
        Programs.Clear();
        foreach (var program in shown)
        {
            Programs.Add(new ProgramItemViewModel(this, program));
        }

        SelectedProgram = selectedId is null ? null : Programs.FirstOrDefault(p => p.Program.Id == selectedId);

        var totalSize = shown.Sum(p => p.SizeBytes ?? 0);
        SummaryText = $"{shown.Count.ToString("N0", SizeFormatter.Culture)} programs, " +
            $"{SizeFormatter.Format(totalSize)} reported by the programs themselves";
    }
}

/// <summary>A program that winget can update.</summary>
public sealed partial class UpdateItemViewModel(AppsViewModel owner, WingetUpgrade upgrade)
{
    public string Name => upgrade.Name;

    public string Id => upgrade.Id;

    public string VersionText => $"{upgrade.Version} → {upgrade.Available}";

    private bool CanUpdate => upgrade.HasFullId && owner.CanUpdate;

    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private Task Update() => owner.UpdateAsync(this);
}

/// <summary>A row in the list of installed programs.</summary>
public sealed partial class ProgramItemViewModel(AppsViewModel owner, InstalledProgram program)
{
    public InstalledProgram Program { get; } = program;

    public string Name => Program.Name;

    public string Details => string.Join("  ·  ", new[]
    {
        Program.Publisher,
        Program.Version.Length > 0 ? $"Version {Program.Version}" : string.Empty,
        Program.Scope == InstallScope.CurrentUser ? "Only for you" : string.Empty,
    }.Where(s => s.Length > 0));

    public string SizeText => Program.SizeBytes is { } size ? SizeFormatter.Format(size) : "–";

    public string InstallDateText => Program.InstallDate?.ToString("yyyy-MM-dd", SizeFormatter.Culture) ?? string.Empty;

    public bool CanUninstall => Program.CanUninstall;

    public bool HasInstallLocation => Program.InstallLocation is not null;

    [RelayCommand(CanExecute = nameof(CanUninstall))]
    private Task Uninstall() => owner.UninstallAsync(this);

    [RelayCommand(CanExecute = nameof(HasInstallLocation))]
    private void OpenInstallLocation() => owner.OpenInstallLocation(this);
}

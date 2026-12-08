using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinClean.App.Services;
using WinClean.Core;
using WinClean.Core.Cleanup;
using WinClean.Core.Settings;

namespace WinClean.App.ViewModels;

public partial class CleanViewModel : PageViewModel
{
    private readonly TempCleaner _cleaner;
    private readonly IDialogService _dialogs;
    private readonly IAppEnvironment _environment;
    private readonly CleanupLog _log;
    private CancellationTokenSource? _cts;

    public CleanViewModel(
        TempCleaner cleaner,
        IReadOnlyList<CleanupCategory> categories,
        AppSettings settings,
        CleanupLog log,
        IDialogService dialogs,
        IAppEnvironment environment,
        ComponentCleanupViewModel components)
    {
        Components = components;
        _cleaner = cleaner;
        _dialogs = dialogs;
        _environment = environment;
        _log = log;
        MinAgeHours = settings.MinAgeHours;

        foreach (var category in categories)
        {
            var (enabled, note) = Describe(category);
            var selected = settings.SelectedCategoryIds?.Contains(category.Id) ?? category.SelectedByDefault;
            var item = new CategoryItemViewModel(category, enabled, note, selected);
            item.SelectionChanged += (_, _) => UpdateSummary();
            Items.Add(item);
        }

        ShowAdminButton = !environment.IsAdministrator && categories.Any(c => c.RequiresAdmin);
        UpdateSummary();
    }

    public override string Title => "Clean";

    public ObservableCollection<CategoryItemViewModel> Items { get; } = [];

    /// <summary>Old Windows components, cleaned by DISM instead of by deleting files.</summary>
    public ComponentCleanupViewModel Components { get; }

    public bool ShowAdminButton { get; }

    /// <summary>Files newer than this many hours are kept. Nullable because NumericUpDown can be empty.</summary>
    [ObservableProperty]
    private decimal? _minAgeHours;

    [ObservableProperty]
    private bool _dryRun;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    [NotifyCanExecuteChangedFor(nameof(CleanCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _summaryText = string.Empty;

    private int MinAgeHoursValue => (int)Math.Clamp(MinAgeHours ?? 24, 0, 24 * 365);

    /// <summary>Saves the selection and age limit in the settings for the next start.</summary>
    public void ApplyToSettings(AppSettings settings)
    {
        settings.MinAgeHours = MinAgeHoursValue;
        settings.SelectedCategoryIds = Items.Where(i => i.IsSelected).Select(i => i.Category.Id).ToList();
    }

    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ScanAsync()
    {
        IsBusy = true;
        _cts = new CancellationTokenSource();
        StatusText = "Scanning...";
        try
        {
            foreach (var item in Items)
            {
                item.SizeText = "…";
            }

            foreach (var item in Items)
            {
                if (!item.Category.IsAvailable)
                {
                    item.Bytes = 0;
                    item.SizeText = "–";
                    continue;
                }

                var size = await _cleaner.MeasureAsync(item.Category, _cts.Token);
                item.Bytes = size.Bytes;
                item.SizeText = SizeFormatter.Format(size.Bytes);
            }

            StatusText = string.Empty;
        }
        catch (OperationCanceledException)
        {
            StatusText = "The scan was cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = $"Something went wrong during the scan: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            UpdateSummary();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task CleanAsync()
    {
        var selected = Items.Where(i => i.IsSelected && i.IsEnabled).ToList();
        if (selected.Count == 0)
        {
            StatusText = "Nothing is selected.";
            return;
        }

        var running = selected.Where(i => _environment.IsRunning(i.Category)).ToList();
        var hours = MinAgeHoursValue;

        var message = new StringBuilder();
        message.AppendLine(DryRun ? "Dry run: nothing is removed, you only see what would be removed." : "The following will be cleaned:");
        message.AppendLine();
        foreach (var item in selected)
        {
            message.AppendLine($"•  {item.Name}  ({item.SizeText})");
        }

        message.AppendLine();
        message.Append(hours > 0
            ? $"Files changed in the last {hours} hours are kept."
            : "All files are removed, even brand new ones.");

        string? option = running.Count > 0
            ? $"{string.Join(", ", running.Select(r => r.Name))}: the browser is running. Try anyway (locked files are skipped)."
            : null;

        var answer = await _dialogs.ConfirmAsync(
            DryRun ? "Dry run" : "Confirm cleanup",
            message.ToString(),
            DryRun ? "Show" : "Clean",
            option);

        if (!answer.Confirmed)
        {
            return;
        }

        IsBusy = true;
        _cts = new CancellationTokenSource();
        var options = new CleanupOptions(TimeSpan.FromHours(hours), DryRun);
        long totalBytes = 0;
        long totalSkipped = 0;

        try
        {
            foreach (var item in Items)
            {
                item.ResultText = string.Empty;
            }

            foreach (var item in selected)
            {
                if (running.Contains(item) && !answer.OptionChecked)
                {
                    item.ResultText = "Skipped, the browser is running";
                    continue;
                }

                StatusText = $"Cleaning {item.Name}...";
                var result = await _cleaner.CleanAsync(item.Category, options, _cts.Token);
                totalBytes += result.BytesFreed;
                totalSkipped += result.SkippedTotal;
                TryLog(result);
                item.ResultText = Describe(result);
            }

            StatusText = DryRun
                ? $"Dry run done. Would free {SizeFormatter.Format(totalBytes)}."
                : $"Done. Freed {SizeFormatter.Format(totalBytes)}."
                  + (totalSkipped > 0 ? $" {totalSkipped} files were skipped." : string.Empty);
        }
        catch (OperationCanceledException)
        {
            StatusText = $"Cancelled. Freed {SizeFormatter.Format(totalBytes)} before stopping.";
        }
        catch (Exception ex)
        {
            StatusText = $"Something went wrong during the cleanup: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }

        if (!DryRun)
        {
            var status = StatusText;
            await ScanAsync();
            StatusText = status;
        }
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel() => _cts?.Cancel();

    [RelayCommand]
    private void RestartAsAdmin()
    {
        if (!_environment.RestartAsAdministrator())
        {
            StatusText = "The app was not restarted as administrator.";
        }
    }

    private void UpdateSummary()
    {
        var chosen = Items.Where(i => i.IsSelected && i.IsEnabled).ToList();
        var bytes = chosen.Sum(i => i.Bytes);
        SummaryText = chosen.Count == 0
            ? "Nothing selected"
            : $"Selected for cleaning: {SizeFormatter.Format(bytes)} in {chosen.Count} categories";
    }

    private void TryLog(CleanupResult result)
    {
        try
        {
            _log.Write(result);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The log must not stop the cleanup.
        }
    }

    private (bool Enabled, string Note) Describe(CleanupCategory category)
    {
        if (!category.IsAvailable)
        {
            return (false, "Not found on this computer");
        }

        if (category.RequiresAdmin && !_environment.IsAdministrator)
        {
            return (false, "Requires administrator");
        }

        if (category.ProcessName is not null)
        {
            return (true, "Cache only, never cookies or passwords");
        }

        return (true, string.Empty);
    }

    private static string Describe(CleanupResult result)
    {
        var text = result.DryRun
            ? $"Would free {SizeFormatter.Format(result.BytesFreed)}"
            : $"Freed {SizeFormatter.Format(result.BytesFreed)}";

        return result.SkippedTotal > 0 ? $"{text}, {result.SkippedTotal} skipped" : text;
    }
}

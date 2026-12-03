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
        IAppEnvironment environment)
    {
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

    public override string Title => "Rensa";

    public ObservableCollection<CategoryItemViewModel> Items { get; } = [];

    public bool ShowAdminButton { get; }

    /// <summary>Filer nyare än så här många timmar lämnas kvar. Nullbar eftersom NumericUpDown kan vara tom.</summary>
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

    /// <summary>Sparar val och åldersgräns i inställningarna inför nästa start.</summary>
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
        StatusText = "Skannar...";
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
            StatusText = "Skanningen avbröts.";
        }
        catch (Exception ex)
        {
            StatusText = $"Något gick fel vid skanningen: {ex.Message}";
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
            StatusText = "Inget är valt.";
            return;
        }

        var running = selected.Where(i => _environment.IsRunning(i.Category)).ToList();
        var hours = MinAgeHoursValue;

        var message = new StringBuilder();
        message.AppendLine(DryRun ? "Torrkörning: inget tas bort, du ser bara vad som skulle tas bort." : "Följande rensas:");
        message.AppendLine();
        foreach (var item in selected)
        {
            message.AppendLine($"•  {item.Name}  ({item.SizeText})");
        }

        message.AppendLine();
        message.Append(hours > 0
            ? $"Filer som ändrats de senaste {hours} timmarna lämnas kvar."
            : "Alla filer tas bort, även helt nya.");

        string? option = running.Count > 0
            ? $"{string.Join(", ", running.Select(r => r.Name))}: webbläsaren är igång. Försök ändå (låsta filer hoppas över)."
            : null;

        var answer = await _dialogs.ConfirmAsync(
            DryRun ? "Torrkörning" : "Bekräfta rensning",
            message.ToString(),
            DryRun ? "Visa" : "Rensa",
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
                    item.ResultText = "Hoppades över, webbläsaren är igång";
                    continue;
                }

                StatusText = $"Rensar {item.Name}...";
                var result = await _cleaner.CleanAsync(item.Category, options, _cts.Token);
                totalBytes += result.BytesFreed;
                totalSkipped += result.SkippedTotal;
                TryLog(result);
                item.ResultText = Describe(result);
            }

            StatusText = DryRun
                ? $"Torrkörning klar. Skulle frigöra {SizeFormatter.Format(totalBytes)}."
                : $"Klart. Frigjorde {SizeFormatter.Format(totalBytes)}."
                  + (totalSkipped > 0 ? $" {totalSkipped} filer hoppades över." : string.Empty);
        }
        catch (OperationCanceledException)
        {
            StatusText = $"Avbrutet. Hann frigöra {SizeFormatter.Format(totalBytes)}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Något gick fel vid rensningen: {ex.Message}";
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
            StatusText = "Appen startades inte om som administratör.";
        }
    }

    private void UpdateSummary()
    {
        var chosen = Items.Where(i => i.IsSelected && i.IsEnabled).ToList();
        var bytes = chosen.Sum(i => i.Bytes);
        SummaryText = chosen.Count == 0
            ? "Inget valt"
            : $"Valt att rensa: {SizeFormatter.Format(bytes)} i {chosen.Count} kategorier";
    }

    private void TryLog(CleanupResult result)
    {
        try
        {
            _log.Write(result);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Loggen får inte stoppa rensningen.
        }
    }

    private (bool Enabled, string Note) Describe(CleanupCategory category)
    {
        if (!category.IsAvailable)
        {
            return (false, "Finns inte på den här datorn");
        }

        if (category.RequiresAdmin && !_environment.IsAdministrator)
        {
            return (false, "Kräver administratör");
        }

        if (category.ProcessName is not null)
        {
            return (true, "Bara cache, aldrig cookies eller lösenord");
        }

        return (true, string.Empty);
    }

    private static string Describe(CleanupResult result)
    {
        var text = result.DryRun
            ? $"Skulle frigöra {SizeFormatter.Format(result.BytesFreed)}"
            : $"Frigjorde {SizeFormatter.Format(result.BytesFreed)}";

        return result.SkippedTotal > 0 ? $"{text}, {result.SkippedTotal} överhoppade" : text;
    }
}

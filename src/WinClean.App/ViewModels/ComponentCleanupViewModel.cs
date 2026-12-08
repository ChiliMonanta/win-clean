using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinClean.App.Services;
using WinClean.Core;
using WinClean.Core.Repair;

namespace WinClean.App.ViewModels;

/// <summary>The card on the Clean page that runs DISM /StartComponentCleanup with administrator rights.</summary>
public sealed partial class ComponentCleanupViewModel(IRepairService repair, IDialogService dialogs) : ObservableObject
{
    private static readonly RepairStep Step = RepairSteps.CleanupComponents;

    public string Name => Step.Name;

    public string Description => Step.Description;

    public string CommandText => Step.CommandText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CleanUpCommand))]
    private bool _isRunning;

    [ObservableProperty]
    private bool _hasPercent;

    [ObservableProperty]
    private double _percent;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private bool _hasProblem;

    private bool CanCleanUp => !IsRunning;

    [RelayCommand(CanExecute = nameof(CanCleanUp))]
    private async Task CleanUp()
    {
        var answer = await dialogs.ConfirmAsync(
            "Clean up old Windows components",
            "DISM removes old versions of Windows components that newer updates have replaced.\n\n" +
            "Installed updates stay, and the newest ones can still be uninstalled. " +
            "It can take 5–30 minutes, and Windows may feel slower while it runs.\n\n" +
            "Windows asks for administrator rights.",
            "Clean up");
        if (!answer.Confirmed)
        {
            return;
        }

        var freeBefore = FreeSpace();
        IsRunning = true;
        HasProblem = false;
        HasPercent = false;
        StatusText = "Windows asks for administrator rights...";
        RepairStepResult? result = null;

        try
        {
            var started = await repair.RunAsync([Step], e =>
            {
                switch (e.Type)
                {
                    case RepairEventType.StepStarted:
                        StatusText = "Running...";
                        break;
                    case RepairEventType.Progress when e.Percent is { } percent:
                        HasPercent = true;
                        Percent = percent;
                        StatusText = $"Running... {percent.ToString("0", CultureInfo.InvariantCulture)}%";
                        break;
                    case RepairEventType.StepFinished:
                        result = new RepairStepResult(Step.Kind, e.ExitCode ?? -1, e.Outcome ?? RepairOutcome.Finished, e.Text ?? string.Empty);
                        break;
                    case RepairEventType.Error:
                        HasProblem = true;
                        StatusText = e.Text ?? "Something went wrong.";
                        break;
                }
            }, CancellationToken.None);

            if (!started)
            {
                StatusText = "Not started. It needs administrator rights.";
            }
            else if (result is { Outcome: RepairOutcome.Failed })
            {
                HasProblem = true;
                StatusText = result.Summary;
            }
            else if (result is not null)
            {
                var freed = FreeSpace() - freeBefore;
                StatusText = freed > 1024 * 1024
                    ? $"Done. Freed about {SizeFormatter.Format(freed)}."
                    : "Done. There was little or nothing to remove.";
            }
        }
        catch (Exception ex)
        {
            HasProblem = true;
            StatusText = $"Something went wrong: {ex.Message}";
        }
        finally
        {
            IsRunning = false;
        }
    }

    private static long FreeSpace()
    {
        try
        {
            return new DriveInfo(RepairSteps.SystemDrive).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return 0;
        }
    }
}

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinClean.App.Services;
using WinClean.Core.Repair;

namespace WinClean.App.ViewModels;

public partial class RepairViewModel : PageViewModel
{
    private static readonly string CbsLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Logs", "CBS", "CBS.log");

    private readonly IRepairService _repair;
    private readonly IDialogService _dialogs;
    private readonly IAppEnvironment _environment;
    private readonly StringBuilder _log = new();
    private CancellationTokenSource? _stop;
    private bool _hadError;

    public RepairViewModel(IRepairService repair, IDialogService dialogs, IAppEnvironment environment)
    {
        _repair = repair;
        _dialogs = dialogs;
        _environment = environment;

        foreach (var step in RepairSteps.Standard)
        {
            Steps.Add(new RepairStepItemViewModel(this, step));
        }

        FixDisk = new RepairStepItemViewModel(this, RepairSteps.FixDisk) { StatusText = string.Empty };
    }

    public override string Title => "Repair";

    /// <summary>The three checks, in the order Run all uses.</summary>
    public ObservableCollection<RepairStepItemViewModel> Steps { get; } = [];

    /// <summary>Only offered after the disk check has found problems.</summary>
    public RepairStepItemViewModel FixDisk { get; }

    [ObservableProperty]
    private bool _showFixDisk;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    private bool _stopRequested;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _logText = string.Empty;

    public bool CanStart => !IsBusy;

    private bool CanStop => IsBusy && !StopRequested;

    partial void OnIsBusyChanged(bool value)
    {
        foreach (var item in AllItems())
        {
            item.RunCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task RunAll() => RunAsync(RepairSteps.Standard);

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        StopRequested = true;
        _stop?.Cancel();
        StatusText = "Stopping after the current step. A command that has started is not interrupted.";
    }

    [RelayCommand]
    private void OpenCbsLog()
    {
        if (File.Exists(CbsLogPath))
        {
            _environment.OpenInExplorer(CbsLogPath);
        }
        else
        {
            StatusText = "CBS.log was not found.";
        }
    }

    [RelayCommand]
    private Task CopyOutput() => _dialogs.CopyTextAsync(_log.ToString());

    public async Task RunAsync(IReadOnlyList<RepairStep> steps)
    {
        if (IsBusy || steps.Count == 0)
        {
            return;
        }

        if (steps.Any(s => s.Kind == RepairStepKind.FixDisk) && !await ConfirmFixDiskAsync())
        {
            return;
        }

        var items = steps.Select(Find).OfType<RepairStepItemViewModel>().ToList();
        IsBusy = true;
        StopRequested = false;
        _hadError = false;
        var stop = new CancellationTokenSource();
        _stop = stop;

        foreach (var item in items)
        {
            item.Reset("Waiting...", waiting: true);
        }

        AppendLog($"=== {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} ===");
        StatusText = "Windows asks for administrator rights...";

        try
        {
            var started = await _repair.RunAsync(steps, OnEvent, stop.Token);
            if (!started)
            {
                foreach (var item in items)
                {
                    item.Reset("Not run");
                }

                StatusText = "The repair did not start. It needs administrator rights.";
                AppendLog("Not started: no administrator rights.");
                return;
            }

            if (!_hadError && !StopRequested)
            {
                StatusText = "Done.";
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Something went wrong: {ex.Message}";
        }
        finally
        {
            foreach (var item in items.Where(i => i.IsWaiting || i.IsRunning))
            {
                item.Reset(StopRequested ? "Skipped" : "Not run");
            }

            _stop = null;
            stop.Dispose();
            IsBusy = false;
            StopRequested = false;
        }
    }

    private void OnEvent(RepairEvent e)
    {
        var item = e.StepId is null ? null : FindById(e.StepId);
        switch (e.Type)
        {
            case RepairEventType.StepStarted when item is not null:
                item.Start();
                StatusText = $"{item.Name}...";
                AppendLog($"> {e.Text ?? item.CommandText}");
                break;

            case RepairEventType.Output:
                AppendLog(e.Text ?? string.Empty);
                break;

            case RepairEventType.Progress when item is not null && e.Percent is { } percent:
                item.SetProgress(percent);
                break;

            case RepairEventType.StepFinished when item is not null:
                item.Finish(e.Outcome ?? RepairOutcome.Finished, e.Text ?? string.Empty);
                AppendLog(string.Empty);
                if (item.Step.Kind == RepairStepKind.CheckDisk)
                {
                    ShowFixDisk = e.Outcome == RepairOutcome.NeedsDiskRepair;
                    if (ShowFixDisk)
                    {
                        FixDisk.Reset(string.Empty);
                    }
                }

                break;

            case RepairEventType.Stopped:
                StatusText = "Stopped. The remaining steps were skipped.";
                break;

            case RepairEventType.Error:
                _hadError = true;
                StatusText = e.Text ?? "Something went wrong.";
                AppendLog(StatusText);
                break;
        }
    }

    private async Task<bool> ConfirmFixDiskAsync()
    {
        var answer = await _dialogs.ConfirmAsync(
            "Fix the disk at restart",
            "chkdsk will fix the errors on the system drive the next time Windows starts.\n\n" +
            "Startup takes longer than usual while it runs, usually a few minutes. Do not turn off the computer during it.\n\n" +
            "Windows asks for administrator rights.",
            "Schedule fix");
        return answer.Confirmed;
    }

    private void AppendLog(string line)
    {
        _log.Append(line).Append('\n');
        LogText = _log.ToString();
    }

    private IEnumerable<RepairStepItemViewModel> AllItems() => Steps.Append(FixDisk);

    private RepairStepItemViewModel? Find(RepairStep step) => FindById(step.Id);

    private RepairStepItemViewModel? FindById(string id) => AllItems().FirstOrDefault(i => i.Step.Id == id);
}

/// <summary>One repair command on the Repair page.</summary>
public sealed partial class RepairStepItemViewModel : ObservableObject
{
    private readonly RepairViewModel _owner;
    private DateTime _startedAt;

    public RepairStepItemViewModel(RepairViewModel owner, RepairStep step)
    {
        _owner = owner;
        Step = step;
    }

    public RepairStep Step { get; }

    public string Name => Step.Name;

    public string Description => Step.Description;

    public string CommandText => Step.CommandText;

    [ObservableProperty]
    private string _statusText = "Not run";

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private bool _isWaiting;

    [ObservableProperty]
    private bool _hasPercent;

    [ObservableProperty]
    private double _percent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private RepairOutcome? _outcome;

    /// <summary>True when the result needs attention.</summary>
    public bool HasProblem => Outcome is RepairOutcome.Failed or RepairOutcome.NeedsDiskRepair;

    private bool CanRun => _owner.CanStart;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task Run() => _owner.RunAsync([Step]);

    internal void Reset(string status, bool waiting = false)
    {
        IsWaiting = waiting;
        IsRunning = false;
        HasPercent = false;
        Percent = 0;
        Outcome = null;
        StatusText = status;
    }

    internal void Start()
    {
        _startedAt = DateTime.Now;
        IsWaiting = false;
        IsRunning = true;
        HasPercent = false;
        StatusText = "Running...";
    }

    internal void SetProgress(double percent)
    {
        HasPercent = true;
        Percent = percent;
        StatusText = $"Running... {percent.ToString("0", CultureInfo.InvariantCulture)}%";
    }

    internal void Finish(RepairOutcome outcome, string summary)
    {
        IsWaiting = false;
        IsRunning = false;
        HasPercent = false;
        Outcome = outcome;
        var minutes = (DateTime.Now - _startedAt).TotalMinutes;
        var duration = minutes < 1 ? "under a minute" : $"{Math.Round(minutes).ToString(CultureInfo.InvariantCulture)} min";
        StatusText = $"{summary} ({duration})";
    }
}

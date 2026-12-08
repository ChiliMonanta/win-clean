using System.ComponentModel;
using System.Diagnostics;
using WinClean.Core;
using WinClean.Core.Repair;

namespace WinClean.App.Services;

/// <summary>Runs repair commands with administrator rights. An interface so it can be replaced in tests.</summary>
public interface IRepairService
{
    /// <summary>
    /// Runs the steps and calls <paramref name="onEvent"/> for everything that happens, on the caller's thread.
    /// Cancelling <paramref name="stopToken"/> skips the steps that have not started; a running command is not interrupted.
    /// False if the run never started, for example because the user said no in the UAC prompt.
    /// </summary>
    Task<bool> RunAsync(IReadOnlyList<RepairStep> steps, Action<RepairEvent> onEvent, CancellationToken stopToken);
}

/// <summary>
/// Starts WinClean.exe again through UAC in worker mode and follows the events it writes to a file.
/// Only that short-lived process is elevated, never the app itself.
/// </summary>
public sealed class ElevatedRepairService : IRepairService
{
    private const int RunsToKeep = 10;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    public static string RunDirectory { get; } = Path.Combine(AppPaths.DataDirectory, "repair");

    public async Task<bool> RunAsync(
        IReadOnlyList<RepairStep> steps, Action<RepairEvent> onEvent, CancellationToken stopToken)
    {
        var exe = Environment.ProcessPath;
        if (exe is null || steps.Count == 0)
        {
            return false;
        }

        Directory.CreateDirectory(RunDirectory);
        PruneOldRuns();

        // Created here, as the normal user, so the app can always read it.
        var eventsPath = Path.Combine(RunDirectory, $"repair-{DateTime.Now:yyyyMMdd-HHmmss-fff}.jsonl");
        File.WriteAllBytes(eventsPath, []);
        var stopPath = RepairEventFile.StopFilePath(eventsPath);

        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo(exe, RepairWorker.BuildArguments(steps, eventsPath))
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
        }
        catch (Win32Exception)
        {
            // The user pressed No in the UAC prompt.
            TryDelete(eventsPath);
            return false;
        }

        var reader = new RepairEventReader(eventsPath);
        using var registration = stopToken.Register(() => TryCreate(stopPath));
        using (process)
        {
            while (true)
            {
                if (Deliver(reader, onEvent))
                {
                    break;
                }

                if (HasExited(process))
                {
                    // Read what was written just before the exit.
                    if (!Deliver(reader, onEvent))
                    {
                        onEvent(new RepairEvent(RepairEventType.Error, Text: "The repair process stopped unexpectedly."));
                        onEvent(new RepairEvent(RepairEventType.Finished));
                    }

                    break;
                }

                await Task.Delay(PollInterval, CancellationToken.None);
            }
        }

        return true;
    }

    /// <summary>Passes on new events. True when the last event of the run has arrived.</summary>
    private static bool Deliver(RepairEventReader reader, Action<RepairEvent> onEvent)
    {
        foreach (var e in reader.ReadNew())
        {
            onEvent(e);
            if (e.Type == RepairEventType.Finished)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasExited(Process? process)
    {
        if (process is null)
        {
            // Windows did not give a handle to the process; wait for its last event instead.
            return false;
        }

        try
        {
            return process.HasExited;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    private static void PruneOldRuns()
    {
        try
        {
            var old = new DirectoryInfo(RunDirectory)
                .GetFiles("repair-*.jsonl")
                .OrderByDescending(f => f.Name, StringComparer.Ordinal)
                .Skip(RunsToKeep - 1);
            foreach (var file in old)
            {
                TryDelete(file.FullName);
                TryDelete(RepairEventFile.StopFilePath(file.FullName));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Old run files are only kept for reference.
        }
    }

    private static void TryCreate(string path)
    {
        try
        {
            File.WriteAllBytes(path, []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the stop file the remaining steps run as planned.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left behind; removed by a later prune.
        }
    }
}

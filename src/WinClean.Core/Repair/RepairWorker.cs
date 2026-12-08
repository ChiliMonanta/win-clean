namespace WinClean.Core.Repair;

/// <summary>
/// The part of WinClean that runs elevated. The app starts its own exe again through UAC with
/// <see cref="Argument"/>, so only the repair commands get administrator rights, not the whole app.
/// </summary>
public static class RepairWorker
{
    public const string Argument = "--repair-worker";

    public static bool IsWorkerCall(string[] args) => args.Length > 0 && args[0] == Argument;

    /// <summary>The command line for the elevated process, starting with <see cref="Argument"/>.</summary>
    public static string BuildArguments(IEnumerable<RepairStep> steps, string eventsPath) =>
        $"{Argument} --steps {string.Join(',', RepairSteps.InRunOrder(steps).Select(s => s.Id))} --events \"{eventsPath}\"";

    /// <summary>Runs the worker. <paramref name="args"/> is the whole command line, starting with <see cref="Argument"/>.</summary>
    public static int Run(string[] args)
    {
        if (!TryParseArguments(args, out var steps, out var eventsPath, out _))
        {
            return 2;
        }

        using var writer = new RepairEventWriter(eventsPath);
        var stopFile = RepairEventFile.StopFilePath(eventsPath);
        try
        {
            if (!Environment.IsPrivilegedProcess)
            {
                writer.Write(new RepairEvent(RepairEventType.Error, Text: "Administrator rights are needed to run the repair commands."));
                return 1;
            }

            new RepairRunner().RunAsync(steps, writer.Write, () => File.Exists(stopFile)).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            writer.Write(new RepairEvent(RepairEventType.Error, Text: $"The repair stopped unexpectedly: {ex.Message}"));
            return 1;
        }
        finally
        {
            writer.Write(new RepairEvent(RepairEventType.Finished));
            TryDelete(stopFile);
        }
    }

    /// <summary>
    /// Reads "--repair-worker --steps a,b --events C:\path\file.jsonl". Only known step ids are accepted,
    /// so the elevated process can never be made to run anything else.
    /// </summary>
    public static bool TryParseArguments(
        IReadOnlyList<string> args, out IReadOnlyList<RepairStep> steps, out string eventsPath, out string error)
    {
        steps = [];
        eventsPath = string.Empty;
        error = string.Empty;

        string? stepList = null;
        string? path = null;
        var start = args.Count > 0 && args[0] == Argument ? 1 : 0;
        for (var i = start; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--steps" when i + 1 < args.Count:
                    stepList = args[++i];
                    break;
                case "--events" when i + 1 < args.Count:
                    path = args[++i];
                    break;
                default:
                    error = $"Unknown argument: {args[i]}";
                    return false;
            }
        }

        if (string.IsNullOrWhiteSpace(stepList))
        {
            error = "No steps were given.";
            return false;
        }

        var found = new List<RepairStep>();
        foreach (var id in stepList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (RepairSteps.FindById(id) is not { } step)
            {
                error = $"Unknown step: {id}";
                return false;
            }

            found.Add(step);
        }

        if (found.Count == 0)
        {
            error = "No steps were given.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(path)
            || !Path.IsPathFullyQualified(path)
            || !string.Equals(Path.GetExtension(path), ".jsonl", StringComparison.OrdinalIgnoreCase))
        {
            error = "The events file must be a full path to a .jsonl file.";
            return false;
        }

        steps = RepairSteps.InRunOrder(found);
        eventsPath = path;
        return true;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left behind; the app ignores old stop files.
        }
    }
}

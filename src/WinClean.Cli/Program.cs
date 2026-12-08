using WinClean.Core;
using WinClean.Core.Analysis;
using WinClean.Core.Cleanup;
using WinClean.Core.Repair;

// A simple console program for trying out the core library.
Console.OutputEncoding = System.Text.Encoding.UTF8;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
    Console.WriteLine("Cancelling...");
};

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    PrintHelp();
    return 0;
}

var categories = CategoryProvider.GetDefaultCategories();
var cleaner = TempCleaner.CreateDefault(categories);
var culture = SizeFormatter.Culture;

try
{
    return args[0] switch
    {
        "scan" => await ScanAsync(),
        "clean" => await CleanAsync(args[1..]),
        "analyze" => await AnalyzeAsync(args[1..]),
        "repair" => await RepairAsync(args[1..]),
        _ => Unknown(args[0]),
    };
}
catch (OperationCanceledException)
{
    Console.WriteLine("Cancelled.");
    return 130;
}

async Task<int> ScanAsync()
{
    Console.WriteLine($"{"Id",-18} {"Category",-22} {"Size",12} {"Files",9}  Notes");
    long total = 0;
    foreach (var category in categories)
    {
        var size = await cleaner.MeasureAsync(category, cts.Token);
        total += size.Bytes;
        var notes = new List<string>();
        if (category.RequiresAdmin)
        {
            notes.Add("requires admin");
        }

        if (!category.SelectedByDefault)
        {
            notes.Add("not selected by default");
        }

        if (IsRunning(category))
        {
            notes.Add("browser is running");
        }

        Console.WriteLine(
            $"{category.Id,-18} {category.Name,-22} {SizeFormatter.Format(size.Bytes),12} {size.Files.ToString("N0", culture),9}  {string.Join(", ", notes)}");
    }

    Console.WriteLine();
    Console.WriteLine($"Total: {SizeFormatter.Format(total)}");
    return 0;
}

async Task<int> CleanAsync(string[] options)
{
    var dryRun = false;
    var yes = false;
    var minAgeHours = 24;
    var ids = new List<string>();

    for (var i = 0; i < options.Length; i++)
    {
        switch (options[i])
        {
            case "--dry-run":
                dryRun = true;
                break;
            case "--yes":
                yes = true;
                break;
            case "--min-age" when i + 1 < options.Length && int.TryParse(options[i + 1], out var hours) && hours >= 0:
                minAgeHours = hours;
                i++;
                break;
            default:
                ids.Add(options[i]);
                break;
        }
    }

    var unknown = ids.Where(id => categories.All(c => c.Id != id)).ToList();
    if (unknown.Count > 0)
    {
        Console.Error.WriteLine($"Unknown category: {string.Join(", ", unknown)}. Run 'winclean scan' to see them all.");
        return 1;
    }

    var selected = ids.Count > 0
        ? categories.Where(c => ids.Contains(c.Id)).ToList()
        : categories.Where(c => c.SelectedByDefault).ToList();

    var runnable = new List<CleanupCategory>();
    foreach (var category in selected)
    {
        if (category.RequiresAdmin && !Environment.IsPrivilegedProcess)
        {
            Console.WriteLine($"Skipping {category.Name}: run the program as administrator to clean it.");
        }
        else if (IsRunning(category))
        {
            Console.WriteLine($"Skipping {category.Name}: close the browser first.");
        }
        else
        {
            runnable.Add(category);
        }
    }

    if (runnable.Count == 0)
    {
        Console.WriteLine("Nothing to clean.");
        return 0;
    }

    if (!dryRun && !yes)
    {
        Console.WriteLine($"Removing files older than {minAgeHours} hours in: {string.Join(", ", runnable.Select(c => c.Name))}");
        Console.Write("Continue? (y/n) ");
        var answer = Console.ReadLine()?.Trim().ToLowerInvariant();
        if (answer is not ("y" or "yes"))
        {
            Console.WriteLine("Cancelled, nothing was removed.");
            return 0;
        }
    }

    var cleanupOptions = new CleanupOptions(TimeSpan.FromHours(minAgeHours), dryRun);
    var log = CleanupLog.CreateDefault();
    long totalBytes = 0;
    long totalSkipped = 0;

    foreach (var category in runnable)
    {
        var result = await cleaner.CleanAsync(category, cleanupOptions, cts.Token);
        totalBytes += result.BytesFreed;
        totalSkipped += result.SkippedTotal;
        log.Write(result);

        var verb = dryRun ? "would remove" : "removed";
        Console.WriteLine(
            $"{category.Name}: {verb} {result.FilesDeleted.ToString("N0", culture)} files ({SizeFormatter.Format(result.BytesFreed)}), " +
            $"skipped {result.SkippedTooNew} new, {result.SkippedLocked} locked, {result.SkippedProtected} protected");

        if (dryRun)
        {
            foreach (var file in result.PlannedFiles.Take(20))
            {
                Console.WriteLine($"    {file}");
            }

            if (result.PlannedFiles.Count > 20)
            {
                Console.WriteLine($"    ... and {result.FilesDeleted - 20} more");
            }
        }
    }

    Console.WriteLine();
    Console.WriteLine(dryRun
        ? $"Dry run done. Would free {SizeFormatter.Format(totalBytes)}."
        : $"Done. Freed {SizeFormatter.Format(totalBytes)}. {totalSkipped} files were skipped.");
    return 0;
}

async Task<int> AnalyzeAsync(string[] options)
{
    var path = options.FirstOrDefault(o => !o.StartsWith("--", StringComparison.Ordinal))
        ?? Path.GetPathRoot(Environment.SystemDirectory)
        ?? @"C:\";
    var top = 15;
    var topIndex = Array.IndexOf(options, "--top");
    if (topIndex >= 0 && topIndex + 1 < options.Length && int.TryParse(options[topIndex + 1], out var n) && n > 0)
    {
        top = n;
        if (string.Equals(path, options[topIndex + 1], StringComparison.Ordinal))
        {
            path = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        }
    }

    Console.WriteLine($"Analyzing {path} ...");
    var progress = new Progress<ScanProgress>(p =>
        Console.Write($"\r{p.FilesScanned.ToString("N0", culture)} files, {SizeFormatter.Format(p.BytesScanned)}          "));
    var result = await new DiskScanner { LargestFilesCount = top }.ScanAsync(path, progress, cts.Token);
    Console.WriteLine();
    Console.WriteLine();

    var root = result.Root;
    Console.WriteLine(
        $"{root.FullPath}: {SizeFormatter.Format(root.Size)} in {root.FileCount.ToString("N0", culture)} files " +
        $"({result.Duration.TotalSeconds.ToString("0.0", culture)} s)");
    Console.WriteLine();
    Console.WriteLine("Largest folders:");
    foreach (var child in root.Children.Take(top))
    {
        var share = root.Size > 0 ? (double)child.Size / root.Size : 0;
        var bar = new string('█', (int)Math.Round(share * 30));
        var denied = child.IsAccessDenied ? "  (partly unreadable)" : string.Empty;
        Console.WriteLine($"  {SizeFormatter.Format(child.Size),10}  {share.ToString("P1", culture),8}  {bar,-30}  {child.Name}{denied}");
    }

    if (root.LooseFilesSize > 0)
    {
        Console.WriteLine($"  {SizeFormatter.Format(root.LooseFilesSize),10}  (files directly in the folder)");
    }

    Console.WriteLine();
    Console.WriteLine("Largest files:");
    foreach (var file in result.LargestFiles)
    {
        Console.WriteLine($"  {SizeFormatter.Format(file.Size),10}  {file.FullPath}");
    }

    return 0;
}

async Task<int> RepairAsync(string[] options)
{
    var steps = new List<RepairStep>();
    foreach (var id in options)
    {
        if (RepairSteps.FindById(id) is not { } step)
        {
            Console.Error.WriteLine(
                $"Unknown repair step: {id}. Use {string.Join(", ", RepairSteps.All.Select(s => s.Id))}.");
            return 1;
        }

        steps.Add(step);
    }

    if (steps.Count == 0)
    {
        steps.AddRange(RepairSteps.Standard);
    }

    if (!Environment.IsPrivilegedProcess)
    {
        Console.Error.WriteLine("The repair commands need administrator rights. Run winclean from a terminal opened as administrator.");
        return 1;
    }

    if (steps.Any(s => s.Kind == RepairStepKind.FixDisk))
    {
        Console.Write("chkdsk will fix the system drive the next time Windows starts. Continue? (y/n) ");
        var answer = Console.ReadLine()?.Trim().ToLowerInvariant();
        if (answer is not ("y" or "yes"))
        {
            Console.WriteLine("Cancelled.");
            return 0;
        }
    }

    // Ctrl+C skips the remaining steps; a running command is never interrupted.
    var progressShown = false;
    var results = await new RepairRunner().RunAsync(steps, e =>
    {
        if (e.Type != RepairEventType.Progress && progressShown)
        {
            Console.WriteLine();
            progressShown = false;
        }

        switch (e.Type)
        {
            case RepairEventType.StepStarted:
                Console.WriteLine($"> {e.Text}");
                break;
            case RepairEventType.Output:
                Console.WriteLine($"  {e.Text}");
                break;
            case RepairEventType.Progress:
                Console.Write($"\r  {e.Percent?.ToString("0", culture)}%   ");
                progressShown = true;
                break;
            case RepairEventType.StepFinished:
                Console.WriteLine($"= {e.Text}");
                Console.WriteLine();
                break;
            case RepairEventType.Stopped:
                Console.WriteLine("Stopped. The remaining steps were skipped.");
                break;
        }
    }, () => cts.IsCancellationRequested);

    if (results.Any(r => r.Outcome == RepairOutcome.NeedsDiskRepair))
    {
        Console.WriteLine("The disk check found problems. Run 'winclean repair fix-disk' to fix them at the next restart.");
    }

    return results.Any(r => r.Outcome == RepairOutcome.Failed) ? 1 : 0;
}

static bool IsRunning(CleanupCategory category) => ProcessCheck.IsRunning(category);

static int Unknown(string command)
{
    Console.Error.WriteLine($"Unknown command: {command}");
    PrintHelp();
    return 1;
}

static void PrintHelp()
{
    Console.WriteLine("""
        WinClean - clean temp files and see what takes up space

        Usage:
          winclean scan                         Show temp categories and how much space they use
          winclean clean [id ...] [options]     Clean the default categories, or the ids you give
              --dry-run                         Show what would be removed, remove nothing
              --min-age <hours>                 Keep files newer than this (default 24)
              --yes                             Do not ask for confirmation
          winclean analyze [folder] [--top N]   Show the largest folders and files (default C:\)
          winclean repair [step ...]            Check and repair Windows (needs administrator rights)
                                                Steps: check-disk, restore-health, system-files (default: all three)
                                                fix-disk: fix disk errors at the next restart
                                                cleanup-components: remove old Windows components to free space

        Examples:
          winclean clean --dry-run
          winclean clean user-temp browser-edge
          winclean analyze C:\Users --top 20
          winclean repair check-disk
        """);
}

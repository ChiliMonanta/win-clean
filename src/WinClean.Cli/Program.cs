using System.Diagnostics;
using System.Globalization;
using WinClean.Core;
using WinClean.Core.Analysis;
using WinClean.Core.Cleanup;

// Enkelt konsolprogram för att prova kärnbiblioteket innan gränssnittet finns.
Console.OutputEncoding = System.Text.Encoding.UTF8;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
    Console.WriteLine("Avbryter...");
};

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    PrintHelp();
    return 0;
}

var categories = CategoryProvider.GetDefaultCategories();
var cleaner = TempCleaner.CreateDefault(categories);

try
{
    return args[0] switch
    {
        "scan" => await ScanAsync(),
        "clean" => await CleanAsync(args[1..]),
        "analyze" => await AnalyzeAsync(args[1..]),
        _ => Unknown(args[0]),
    };
}
catch (OperationCanceledException)
{
    Console.WriteLine("Avbrutet.");
    return 130;
}

async Task<int> ScanAsync()
{
    Console.WriteLine($"{"Id",-18} {"Kategori",-22} {"Storlek",12} {"Filer",9}  Anmärkning");
    long total = 0;
    foreach (var category in categories)
    {
        var size = await cleaner.MeasureAsync(category, cts.Token);
        total += size.Bytes;
        var notes = new List<string>();
        if (category.RequiresAdmin)
        {
            notes.Add("kräver admin");
        }

        if (!category.SelectedByDefault)
        {
            notes.Add("ej förvald");
        }

        if (IsRunning(category))
        {
            notes.Add("webbläsaren är igång");
        }

        Console.WriteLine(
            $"{category.Id,-18} {category.Name,-22} {SizeFormatter.Format(size.Bytes),12} {size.Files,9}  {string.Join(", ", notes)}");
    }

    Console.WriteLine();
    Console.WriteLine($"Totalt: {SizeFormatter.Format(total)}");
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
        Console.Error.WriteLine($"Okänd kategori: {string.Join(", ", unknown)}. Kör 'winclean scan' för att se alla.");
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
            Console.WriteLine($"Hoppar över {category.Name}: kräver att programmet körs som administratör.");
        }
        else if (IsRunning(category))
        {
            Console.WriteLine($"Hoppar över {category.Name}: stäng webbläsaren först.");
        }
        else
        {
            runnable.Add(category);
        }
    }

    if (runnable.Count == 0)
    {
        Console.WriteLine("Inget att rensa.");
        return 0;
    }

    if (!dryRun && !yes)
    {
        Console.WriteLine($"Rensar filer äldre än {minAgeHours} timmar i: {string.Join(", ", runnable.Select(c => c.Name))}");
        Console.Write("Fortsätta? (j/n) ");
        var answer = Console.ReadLine()?.Trim().ToLowerInvariant();
        if (answer is not ("j" or "ja" or "y" or "yes"))
        {
            Console.WriteLine("Avbrutet, inget togs bort.");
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

        var verb = dryRun ? "skulle ta bort" : "tog bort";
        Console.WriteLine(
            $"{category.Name}: {verb} {result.FilesDeleted} filer ({SizeFormatter.Format(result.BytesFreed)}), " +
            $"hoppade över {result.SkippedTooNew} nya, {result.SkippedLocked} låsta, {result.SkippedProtected} skyddade");

        if (dryRun)
        {
            foreach (var file in result.PlannedFiles.Take(20))
            {
                Console.WriteLine($"    {file}");
            }

            if (result.PlannedFiles.Count > 20)
            {
                Console.WriteLine($"    ... och {result.FilesDeleted - 20} till");
            }
        }
    }

    Console.WriteLine();
    Console.WriteLine(dryRun
        ? $"Torrkörning klar. Skulle frigöra {SizeFormatter.Format(totalBytes)}."
        : $"Klart. Frigjorde {SizeFormatter.Format(totalBytes)}. {totalSkipped} filer hoppades över.");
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

    Console.WriteLine($"Analyserar {path} ...");
    var progress = new Progress<ScanProgress>(p =>
        Console.Write($"\r{p.FilesScanned:N0} filer, {SizeFormatter.Format(p.BytesScanned)}          "));
    var result = await new DiskScanner { LargestFilesCount = top }.ScanAsync(path, progress, cts.Token);
    Console.WriteLine();
    Console.WriteLine();

    var root = result.Root;
    Console.WriteLine($"{root.FullPath}: {SizeFormatter.Format(root.Size)} i {root.FileCount:N0} filer ({result.Duration.TotalSeconds:0.0} s)");
    Console.WriteLine();
    Console.WriteLine("Största mapparna:");
    foreach (var child in root.Children.Take(top))
    {
        var share = root.Size > 0 ? (double)child.Size / root.Size : 0;
        var bar = new string('█', (int)Math.Round(share * 30));
        var denied = child.IsAccessDenied ? "  (delvis ej läsbar)" : string.Empty;
        Console.WriteLine($"  {SizeFormatter.Format(child.Size),10}  {share.ToString("P1", CultureInfo.GetCultureInfo("sv-SE")),8}  {bar,-30}  {child.Name}{denied}");
    }

    if (root.LooseFilesSize > 0)
    {
        Console.WriteLine($"  {SizeFormatter.Format(root.LooseFilesSize),10}  (lösa filer i mappen)");
    }

    Console.WriteLine();
    Console.WriteLine("Största filerna:");
    foreach (var file in result.LargestFiles)
    {
        Console.WriteLine($"  {SizeFormatter.Format(file.Size),10}  {file.FullPath}");
    }

    return 0;
}

static bool IsRunning(CleanupCategory category)
{
    if (category.ProcessName is null)
    {
        return false;
    }

    var processes = Process.GetProcessesByName(category.ProcessName);
    var running = processes.Length > 0;
    foreach (var process in processes)
    {
        process.Dispose();
    }

    return running;
}

static int Unknown(string command)
{
    Console.Error.WriteLine($"Okänt kommando: {command}");
    PrintHelp();
    return 1;
}

static void PrintHelp()
{
    Console.WriteLine("""
        WinClean - rensa tempfiler och se vad som tar plats

        Användning:
          winclean scan                         Visa tempkategorier och hur mycket de tar
          winclean clean [id ...] [flaggor]     Rensa förvalda kategorier, eller de id du anger
              --dry-run                         Visa vad som skulle tas bort, ta inte bort något
              --min-age <timmar>                Lämna filer nyare än så här (standard 24)
              --yes                             Fråga inte om bekräftelse
          winclean analyze [mapp] [--top N]     Visa största mappar och filer (standard C:\)

        Exempel:
          winclean clean --dry-run
          winclean clean user-temp browser-edge
          winclean analyze C:\Users --top 20
        """);
}

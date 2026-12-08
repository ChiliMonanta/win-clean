using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using WinClean.Core.Repair;

namespace WinClean.Core.Apps;

/// <summary>A program that winget can update.</summary>
public sealed record WingetUpgrade(string Name, string Id, string Version, string Available, string Source)
{
    /// <summary>False when winget shortened the id with "…" to fit its table; then it cannot be updated by id.</summary>
    public bool HasFullId => Id.Length > 0 && !Id.Contains('…') && !Id.Contains('"');
}

/// <param name="Found">False if winget is not installed.</param>
public sealed record WingetListResult(bool Found, int ExitCode, IReadOnlyList<WingetUpgrade> Upgrades);

/// <param name="Started">False if the command could not be started.</param>
public sealed record CommandResult(bool Started, int ExitCode, IReadOnlyList<string> Lines);

/// <summary>Uses the Windows Package Manager (winget) to find and install newer versions of programs.</summary>
public sealed partial class WingetClient
{
    private const string Common = "--accept-source-agreements --disable-interactivity";

    public string FileName { get; init; } = "winget";

    public async Task<WingetListResult> ListUpgradesAsync(CancellationToken ct = default)
    {
        var result = await RunAsync($"upgrade {Common}", onLine: null, ct);
        return result.Started
            ? new WingetListResult(true, result.ExitCode, ParseUpgradeTable(result.Lines))
            : new WingetListResult(false, -1, []);
    }

    /// <summary>Updates one program. Installers run silently, but may ask for administrator rights.</summary>
    public Task<CommandResult> UpgradeAsync(string id, Action<string>? onLine = null)
    {
        if (id.Length == 0 || id.Contains('"') || id.Contains('…'))
        {
            throw new ArgumentException("Not a complete winget id.", nameof(id));
        }

        return RunAsync($"upgrade --id \"{id}\" --exact --silent --accept-package-agreements {Common}", onLine);
    }

    public Task<CommandResult> UpgradeAllAsync(Action<string>? onLine = null) =>
        RunAsync($"upgrade --all --silent --accept-package-agreements {Common}", onLine);

    /// <summary>
    /// Reads the table that "winget upgrade" prints. The column names are translated, so the columns are found
    /// from where the header words start: Name, Id, Version, Available and Source, in that order.
    /// </summary>
    public static IReadOnlyList<WingetUpgrade> ParseUpgradeTable(IReadOnlyList<string> output)
    {
        var lines = output.Select(Clean).ToList();
        var dashes = lines.FindIndex(IsDashLine);
        if (dashes <= 0)
        {
            return [];
        }

        // The table starts at the left edge; anything before the first column name is left over from winget's spinner.
        var header = lines[dashes - 1].TrimStart(' ', '-', '\\', '|', '/');
        var columns = HeaderWord().Matches(header).Select(m => m.Index).ToList();
        if (columns.Count < 4)
        {
            return [];
        }

        var upgrades = new List<WingetUpgrade>();
        for (var i = dashes + 1; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line) || line.Length <= columns[3])
            {
                break;
            }

            string Cell(int index)
            {
                if (index >= columns.Count)
                {
                    return string.Empty;
                }

                var start = Math.Min(columns[index], line.Length);
                var end = index + 1 < columns.Count ? Math.Min(columns[index + 1], line.Length) : line.Length;
                return line[start..end].Trim();
            }

            var upgrade = new WingetUpgrade(Cell(0), Cell(1), Cell(2), Cell(3), Cell(4));
            if (upgrade.Id.Length == 0 || upgrade.Available.Length == 0 || upgrade.Id.Contains(' '))
            {
                break;
            }

            upgrades.Add(upgrade);
        }

        return upgrades;
    }

    /// <summary>Removes terminal colour codes and control characters.</summary>
    public static string Clean(string line)
    {
        var text = AnsiEscape().Replace(line, string.Empty);
        return text.Any(char.IsControl) ? new string(text.Where(c => !char.IsControl(c)).ToArray()) : text;
    }

    private static bool IsDashLine(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length >= 10 && trimmed.All(c => c == '-');
    }

    private async Task<CommandResult> RunAsync(string arguments, Action<string>? onLine, CancellationToken ct = default)
    {
        var startInfo = new ProcessStartInfo(FileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return new CommandResult(false, -1, []);
        }

        if (process is null)
        {
            return new CommandResult(false, -1, []);
        }

        using (process)
        {
            try
            {
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // Already exited.
            }

            var gate = new object();
            var lines = new List<string>();

            async Task ReadAsync(Stream stream)
            {
                // winget writes UTF-8 when its output is redirected.
                var decoder = new ConsoleOutputDecoder(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                var buffer = new byte[4096];
                int read;
                while ((read = await stream.ReadAsync(buffer, CancellationToken.None)) > 0)
                {
                    Handle(decoder.Feed(buffer.AsSpan(0, read)));
                }

                Handle(decoder.Finish());
            }

            void Handle(IReadOnlyList<OutputLine> output)
            {
                foreach (var line in output)
                {
                    lock (gate)
                    {
                        if (!line.IsProgress)
                        {
                            lines.Add(line.Text);
                        }

                        var shown = Clean(line.Text).Trim();
                        if (shown.Length > 1)
                        {
                            onLine?.Invoke(shown);
                        }
                    }
                }
            }

            var stdout = Task.Run(() => ReadAsync(process.StandardOutput.BaseStream), CancellationToken.None);
            var stderr = Task.Run(() => ReadAsync(process.StandardError.BaseStream), CancellationToken.None);
            try
            {
                await Task.WhenAll(stdout, stderr).WaitAsync(ct);
                await process.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                    // Already exited.
                }

                throw;
            }

            lock (gate)
            {
                return new CommandResult(true, process.ExitCode, [.. lines]);
            }
        }
    }

    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial Regex AnsiEscape();

    [GeneratedRegex(@"\S+")]
    private static partial Regex HeaderWord();
}

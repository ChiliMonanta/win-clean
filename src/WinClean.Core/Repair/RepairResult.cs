using System.Globalization;
using System.Text.RegularExpressions;

namespace WinClean.Core.Repair;

public enum RepairOutcome
{
    /// <summary>The command finished and found nothing wrong.</summary>
    NoProblems,

    /// <summary>The command found problems and fixed them.</summary>
    Fixed,

    /// <summary>chkdsk found problems that can only be fixed at restart.</summary>
    NeedsDiskRepair,

    /// <summary>A disk fix is scheduled for the next restart.</summary>
    Scheduled,

    /// <summary>The command finished, but its exit code does not say how it went. The output does.</summary>
    Finished,

    /// <summary>The command failed or could not be started.</summary>
    Failed,
}

public sealed record RepairStepResult(RepairStepKind Kind, int ExitCode, RepairOutcome Outcome, string Summary);

public static partial class RepairResultInterpreter
{
    // DISM error codes that mean the repair files could not be fetched.
    private const int SourceFilesNotFound = unchecked((int)0x800F081F);
    private const int SourceFilesNotFoundAlternate = unchecked((int)0x800F0906);
    private const int SourceFilesNotFoundGroupPolicy = unchecked((int)0x800F0907);

    // DISM cannot clean up while an update waits for a restart.
    private const int RestartPending = unchecked((int)0x800F0806);

    /// <summary>Works out how a step went from its exit code and output. The output can be in any Windows language.</summary>
    /// <param name="fixScheduled">For <see cref="RepairStepKind.FixDisk"/>: whether Windows has a disk check scheduled at boot.</param>
    public static RepairStepResult Interpret(
        RepairStepKind kind, int exitCode, IReadOnlyList<string> output, bool fixScheduled = false) => kind switch
        {
            RepairStepKind.CheckDisk => CheckDisk(exitCode, output),
            RepairStepKind.RestoreHealth => RestoreHealth(exitCode),
            RepairStepKind.CheckSystemFiles => SystemFiles(exitCode, output),
            RepairStepKind.FixDisk => FixDisk(exitCode, fixScheduled),
            RepairStepKind.CleanupComponents => CleanupComponents(exitCode),
            _ => new RepairStepResult(kind, exitCode, RepairOutcome.Finished, $"Finished with exit code {exitCode}."),
        };

    /// <summary>The last percentage on a line, e.g. 45 from "Verification 45% complete." or "[=== 45.0% ===]".</summary>
    public static double? TryParsePercent(string line)
    {
        var matches = PercentPattern().Matches(line);
        if (matches.Count == 0)
        {
            return null;
        }

        var number = matches[^1].Groups[1].Value.Replace(',', '.');
        return double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent)
            ? Math.Clamp(percent, 0, 100)
            : null;
    }

    /// <summary>The last line with text in it, used as a summary in the user's own Windows language.</summary>
    public static string? LastLine(IReadOnlyList<string> output) =>
        output.LastOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim();

    // chkdsk exit codes: 0 no errors, 1 errors fixed, 2 cleanup done without fixing errors, 3 errors not fixed.
    private static RepairStepResult CheckDisk(int exitCode, IReadOnlyList<string> output)
    {
        // The command name in "run chkdsk /spotfix" is not translated, so it can be found in any language.
        var asksForFix = output.Any(l => l.Contains("/spotfix", StringComparison.OrdinalIgnoreCase)
            || ChkdskFixPattern().IsMatch(l));

        return exitCode switch
        {
            3 => new(RepairStepKind.CheckDisk, exitCode, RepairOutcome.NeedsDiskRepair,
                "Problems were found. They are fixed at the next restart."),
            0 or 2 when asksForFix => new(RepairStepKind.CheckDisk, exitCode, RepairOutcome.NeedsDiskRepair,
                "Problems were found. They are fixed at the next restart."),
            0 or 2 => new(RepairStepKind.CheckDisk, exitCode, RepairOutcome.NoProblems, "No problems found."),
            1 => new(RepairStepKind.CheckDisk, exitCode, RepairOutcome.Fixed, "Problems were found and fixed."),
            _ => new(RepairStepKind.CheckDisk, exitCode, RepairOutcome.Failed, $"chkdsk stopped with exit code {exitCode}."),
        };
    }

    private static RepairStepResult RestoreHealth(int exitCode)
    {
        if (exitCode == 0)
        {
            return new(RepairStepKind.RestoreHealth, exitCode, RepairOutcome.NoProblems,
                "Done. The Windows image is healthy or has been repaired.");
        }

        var hint = exitCode is SourceFilesNotFound or SourceFilesNotFoundAlternate or SourceFilesNotFoundGroupPolicy
            ? " The repair files could not be downloaded. Check the internet connection and try again."
            : string.Empty;
        return new(RepairStepKind.RestoreHealth, exitCode, RepairOutcome.Failed,
            $"DISM failed with error 0x{exitCode:X8}.{hint}");
    }

    private static RepairStepResult CleanupComponents(int exitCode)
    {
        if (exitCode == 0)
        {
            return new(RepairStepKind.CleanupComponents, exitCode, RepairOutcome.NoProblems, "Done.");
        }

        var hint = exitCode == RestartPending
            ? " An update is waiting for a restart. Restart Windows and try again."
            : string.Empty;
        return new(RepairStepKind.CleanupComponents, exitCode, RepairOutcome.Failed,
            $"DISM failed with error 0x{exitCode:X8}.{hint}");
    }

    // sfc's exit codes are not documented, but its last line says how it went, in the Windows language.
    private static RepairStepResult SystemFiles(int exitCode, IReadOnlyList<string> output)
    {
        var last = LastLine(output);
        var outcome = exitCode == 0 ? RepairOutcome.NoProblems : RepairOutcome.Finished;
        return new(RepairStepKind.CheckSystemFiles, exitCode, outcome,
            last ?? (exitCode == 0 ? "Done." : $"sfc finished with exit code {exitCode}."));
    }

    private static RepairStepResult FixDisk(int exitCode, bool fixScheduled)
    {
        if (fixScheduled)
        {
            return new(RepairStepKind.FixDisk, exitCode, RepairOutcome.Scheduled,
                "The fix is scheduled. Restart Windows to run it.");
        }

        return exitCode == 0
            ? new(RepairStepKind.FixDisk, exitCode, RepairOutcome.Finished, "chkdsk is done. See the output for details.")
            : new(RepairStepKind.FixDisk, exitCode, RepairOutcome.Failed,
                $"The fix could not be scheduled (exit code {exitCode}). See the output for details.");
    }

    [GeneratedRegex(@"(\d{1,3}(?:[.,]\d+)?)\s?%")]
    private static partial Regex PercentPattern();

    // "chkdsk /f" as a whole word, not "chkdsk /forcedismount" or similar.
    [GeneratedRegex(@"chkdsk(\.exe)?\s+(\w:\s+)?/f\b", RegexOptions.IgnoreCase)]
    private static partial Regex ChkdskFixPattern();
}

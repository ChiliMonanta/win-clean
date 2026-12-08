using System.Text;
using WinClean.Core.Repair;

namespace WinClean.Tests;

public class RepairTests
{
    private static readonly Encoding Oem850;

    static RepairTests()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Oem850 = Encoding.GetEncoding(850);
    }

    // Long enough for the decoder to decide on an encoding.
    private const string Intro = "The type of the file system is NTFS. Volume label is Windows.\r\n";

    [Fact]
    public void Narrow_output_is_split_into_lines()
    {
        var decoder = new ConsoleOutputDecoder(Oem850);

        var lines = Collect(decoder, Oem850.GetBytes(Intro + "Stage 1: Examining basic file system structure ...\r\nDone.\r\n"));

        Assert.Equal(
            new[] { "The type of the file system is NTFS. Volume label is Windows.", "Stage 1: Examining basic file system structure ...", "Done." },
            lines.Select(l => l.Text));
        Assert.All(lines, l => Assert.False(l.IsProgress));
        Assert.Same(Oem850, decoder.DetectedEncoding);
    }

    [Fact]
    public void Oem_characters_are_decoded()
    {
        var decoder = new ConsoleOutputDecoder(Oem850);

        var lines = Collect(decoder, Oem850.GetBytes(Intro + "Filsystemet på volymen är OK.\r\n"));

        Assert.Equal("Filsystemet på volymen är OK.", lines[^1].Text);
    }

    [Fact]
    public void Utf16_output_from_sfc_is_detected()
    {
        var decoder = new ConsoleOutputDecoder(Oem850);
        var text = "\r\r\nBeginning system scan.  This process will take some time.\r\r\n" +
            "Verification 5% complete.\rVerification 100% complete.\r\r\n" +
            "Windows Resource Protection did not find any integrity violations.\r\r\n";

        var lines = Collect(decoder, Encoding.Unicode.GetBytes(text));

        Assert.IsType<UnicodeEncoding>(decoder.DetectedEncoding);
        Assert.Contains(new OutputLine("Verification 5% complete.", true), lines);
        Assert.Contains(new OutputLine("Verification 100% complete.", false), lines);
        Assert.Equal("Windows Resource Protection did not find any integrity violations.", lines[^1].Text);
    }

    [Fact]
    public void Carriage_return_marks_a_progress_line()
    {
        var decoder = new ConsoleOutputDecoder(Oem850);

        var lines = Collect(decoder, Oem850.GetBytes(Intro + "[==   10.0%   ]\r[====  20.0%  ]\r[=====100.0%=====]\r\nThe restore operation completed successfully.\r\n"));

        var expected = new[]
        {
            new OutputLine("[==   10.0%   ]", true),
            new OutputLine("[====  20.0%  ]", true),
            new OutputLine("[=====100.0%=====]", false),
            new OutputLine("The restore operation completed successfully.", false),
        };
        Assert.Equal(expected, lines.Skip(1));
    }

    [Fact]
    public void Bytes_split_anywhere_give_the_same_lines()
    {
        var bytes = Encoding.Unicode.GetBytes("Beginning verification phase of system scan.\r\nVerification 45% complete.\rVerification 90% complete.\r\nDone.\r\n");

        var whole = Collect(new ConsoleOutputDecoder(Oem850), bytes);
        var oneByOne = new List<OutputLine>();
        var decoder = new ConsoleOutputDecoder(Oem850);
        foreach (var b in bytes)
        {
            oneByOne.AddRange(decoder.Feed([b]));
        }

        oneByOne.AddRange(decoder.Finish());

        Assert.Equal(whole, oneByOne);
    }

    [Fact]
    public void Short_output_is_returned_when_the_stream_ends()
    {
        var decoder = new ConsoleOutputDecoder(Oem850);

        Assert.Empty(decoder.Feed(Oem850.GetBytes("Done.")));
        Assert.Equal(new[] { new OutputLine("Done.", false) }, decoder.Finish());
    }

    [Fact]
    public void Pending_text_holds_a_question_without_line_ending()
    {
        var decoder = new ConsoleOutputDecoder(Oem850);

        decoder.Feed(Oem850.GetBytes(Intro + "Chkdsk cannot run because the volume is in use by another\r\nprocess.  Would you like to schedule this volume to be\r\nchecked the next time the system restarts? (Y/N) "));

        Assert.EndsWith("(Y/N) ", decoder.PendingText);
    }

    [Theory]
    [InlineData("Would you like to schedule this volume to be checked the next time the system restarts? (Y/N) ", "Y")]
    [InlineData("Vill du schemalägga en kontroll av volymen nästa gång systemet startas om? (J/N)", "J")]
    [InlineData("Voulez-vous que ce volume soit vérifié au prochain redémarrage du système ? (O/N) ", "O")]
    [InlineData("Stage 1: Examining basic file system structure ...", null)]
    [InlineData("", null)]
    public void Answer_is_the_first_letter_offered(string question, string? answer)
    {
        Assert.Equal(answer, RepairRunner.AnswerFor(question));
    }

    [Theory]
    [InlineData("Verification 45% complete.", 45.0)]
    [InlineData("[==========================60.4%==========                ]", 60.4)]
    [InlineData("Progress: 100 of 4000 done; Stage:  2%; Total: 12%; ETA:   0:01:30 ...", 12.0)]
    [InlineData("Verifieringen är slutförd till 45,5 %.", 45.5)]
    [InlineData("Image Version: 10.0.26100.2605", null)]
    public void Percent_is_read_from_a_line(string line, double? percent)
    {
        Assert.Equal(percent, RepairResultInterpreter.TryParsePercent(line));
    }

    [Theory]
    [InlineData(0, RepairOutcome.NoProblems)]
    [InlineData(1, RepairOutcome.Fixed)]
    [InlineData(2, RepairOutcome.NoProblems)]
    [InlineData(3, RepairOutcome.NeedsDiskRepair)]
    [InlineData(5, RepairOutcome.Failed)]
    public void Chkdsk_exit_code_gives_the_outcome(int exitCode, RepairOutcome outcome)
    {
        var result = RepairResultInterpreter.Interpret(RepairStepKind.CheckDisk, exitCode, ["Done."]);

        Assert.Equal(outcome, result.Outcome);
    }

    [Theory]
    [InlineData("Windows has found problems that must be fixed offline. Please run \"chkdsk /spotfix\" to fix the issues.")]
    [InlineData("Kör chkdsk /f för att åtgärda problemen.")]
    public void Chkdsk_asking_for_a_fix_needs_disk_repair_even_with_exit_code_0(string line)
    {
        var result = RepairResultInterpreter.Interpret(RepairStepKind.CheckDisk, 0, [line]);

        Assert.Equal(RepairOutcome.NeedsDiskRepair, result.Outcome);
    }

    [Fact]
    public void Dism_source_error_explains_the_internet_connection()
    {
        var result = RepairResultInterpreter.Interpret(RepairStepKind.RestoreHealth, unchecked((int)0x800F081F), []);

        Assert.Equal(RepairOutcome.Failed, result.Outcome);
        Assert.Contains("0x800F081F", result.Summary);
        Assert.Contains("internet", result.Summary);
    }

    [Fact]
    public void Sfc_summary_is_its_own_last_line()
    {
        var result = RepairResultInterpreter.Interpret(
            RepairStepKind.CheckSystemFiles, 0, ["Verification 100% complete.", "Windows Resource Protection did not find any integrity violations.", ""]);

        Assert.Equal("Windows Resource Protection did not find any integrity violations.", result.Summary);
    }

    [Fact]
    public void Answered_fix_is_scheduled()
    {
        Assert.Equal(RepairOutcome.Scheduled,
            RepairResultInterpreter.Interpret(RepairStepKind.FixDisk, 0, [], fixScheduled: true).Outcome);
        Assert.Equal(RepairOutcome.Failed,
            RepairResultInterpreter.Interpret(RepairStepKind.FixDisk, 3, [], fixScheduled: false).Outcome);
    }

    [Fact]
    public void Component_cleanup_waiting_for_restart_says_so()
    {
        var failed = RepairResultInterpreter.Interpret(RepairStepKind.CleanupComponents, unchecked((int)0x800F0806), []);

        Assert.Equal(RepairOutcome.Failed, failed.Outcome);
        Assert.Contains("restart", failed.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(RepairOutcome.NoProblems, RepairResultInterpreter.Interpret(RepairStepKind.CleanupComponents, 0, []).Outcome);
    }

    [Fact]
    public void Worker_accepts_component_cleanup()
    {
        Assert.True(RepairWorker.TryParseArguments(
            ["--repair-worker", "--steps", "cleanup-components", "--events", @"C:\x\run.jsonl"], out var steps, out _, out _));
        Assert.Equal(RepairStepKind.CleanupComponents, Assert.Single(steps).Kind);
    }

    [Fact]
    public void Steps_run_in_the_safe_order()
    {
        var order = RepairSteps.InRunOrder([RepairSteps.CheckSystemFiles, RepairSteps.CheckDisk, RepairSteps.RestoreHealth, RepairSteps.CheckDisk]);

        Assert.Equal(
            new[] { RepairStepKind.CheckDisk, RepairStepKind.RestoreHealth, RepairStepKind.CheckSystemFiles },
            order.Select(s => s.Kind));
    }

    [Fact]
    public void Steps_use_full_paths_to_system_tools()
    {
        Assert.All(RepairSteps.All, s => Assert.True(Path.IsPathFullyQualified(s.FileName), s.FileName));
        Assert.Equal("chkdsk C: /scan", RepairSteps.CheckDisk.CommandText.Replace(RepairSteps.SystemDrive, "C:"));
    }

    [Fact]
    public void Worker_arguments_round_trip()
    {
        var path = @"C:\Users\Some One\AppData\Local\WinClean\repair\repair-1.jsonl";
        var commandLine = RepairWorker.BuildArguments([RepairSteps.CheckSystemFiles, RepairSteps.CheckDisk], path);

        var args = SplitCommandLine(commandLine);
        Assert.True(RepairWorker.IsWorkerCall(args));
        Assert.True(RepairWorker.TryParseArguments(args, out var steps, out var eventsPath, out _));
        Assert.Equal(new[] { RepairStepKind.CheckDisk, RepairStepKind.CheckSystemFiles }, steps.Select(s => s.Kind));
        Assert.Equal(path, eventsPath);
    }

    [Theory]
    [InlineData("--repair-worker --steps format-c --events C:\\x\\run.jsonl")]
    [InlineData("--repair-worker --steps check-disk --events run.jsonl")]
    [InlineData("--repair-worker --steps check-disk --events C:\\x\\run.txt")]
    [InlineData("--repair-worker --events C:\\x\\run.jsonl")]
    [InlineData("--repair-worker --steps check-disk --events C:\\x\\run.jsonl --run cmd.exe")]
    public void Worker_rejects_anything_but_known_steps_and_a_jsonl_path(string commandLine)
    {
        Assert.False(RepairWorker.TryParseArguments(SplitCommandLine(commandLine), out _, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Events_are_read_as_the_file_grows()
    {
        using var dir = new TestDirectory();
        var path = dir.Combine("run.jsonl");
        File.WriteAllBytes(path, []);
        var reader = new RepairEventReader(path);

        using (var writer = new RepairEventWriter(path))
        {
            writer.Write(new RepairEvent(RepairEventType.StepStarted, "check-disk", "chkdsk C: /scan"));
            writer.Write(new RepairEvent(RepairEventType.Output, "check-disk", "Ünïcödé åäö \"quoted\""));

            var first = reader.ReadNew();
            Assert.Equal(2, first.Count);
            Assert.Equal("Ünïcödé åäö \"quoted\"", first[1].Text);

            Assert.Empty(reader.ReadNew());

            writer.Write(new RepairEvent(RepairEventType.StepFinished, "check-disk", "No problems found.", ExitCode: 0, Outcome: RepairOutcome.NoProblems));
        }

        // Half a line is kept until the rest arrives.
        File.AppendAllText(path, "{\"Type\":\"Fini");
        var second = reader.ReadNew();
        Assert.Single(second);
        Assert.Equal(RepairOutcome.NoProblems, second[0].Outcome);

        File.AppendAllText(path, "shed\"}\n");
        Assert.Equal(RepairEventType.Finished, Assert.Single(reader.ReadNew()).Type);
    }

    [Fact]
    public async Task Runner_reports_output_progress_and_result()
    {
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var step = new RepairStep(RepairStepKind.CheckSystemFiles, "system-files", "Test", "", cmd, "/c echo Starting the test step now& echo Verification 50% complete.& echo All good.");
        var events = new List<RepairEvent>();

        var result = await new RepairRunner().RunStepAsync(step, events.Add);

        Assert.Equal(RepairEventType.StepStarted, events[0].Type);
        Assert.Contains(events, e => e.Type == RepairEventType.Output && e.Text == "Verification 50% complete.");
        Assert.Contains(events, e => e.Type == RepairEventType.Progress && e.Percent == 50);
        Assert.Equal(RepairEventType.StepFinished, events[^1].Type);
        Assert.Equal(RepairOutcome.NoProblems, result.Outcome);
        Assert.Equal("All good.", result.Summary);
    }

    [Fact]
    public async Task Runner_answers_a_yes_no_question()
    {
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var step = new RepairStep(RepairStepKind.FixDisk, "fix-disk", "Test", "", cmd,
            "/c echo This line is long enough to let the decoder pick an encoding.& set /p answer=Schedule a check at restart? (J/N) & call echo Answer: %answer%",
            AnswerYes: true);
        var events = new List<RepairEvent>();

        var result = await new RepairRunner { QuestionTimeout = TimeSpan.FromSeconds(10) }.RunStepAsync(step, events.Add);

        Assert.Contains(events, e => e.Type == RepairEventType.Output && e.Text?.EndsWith("Answer: J", StringComparison.Ordinal) == true);
        Assert.Equal(RepairOutcome.Scheduled, result.Outcome);
    }

    [Fact]
    public async Task Stop_skips_the_remaining_steps()
    {
        var events = new List<RepairEvent>();

        var results = await new RepairRunner().RunAsync(RepairSteps.Standard, events.Add, shouldStop: () => true);

        Assert.Empty(results);
        Assert.Equal(RepairEventType.Stopped, Assert.Single(events).Type);
    }

    private static List<OutputLine> Collect(ConsoleOutputDecoder decoder, byte[] bytes) =>
        [.. decoder.Feed(bytes), .. decoder.Finish()];

    // Enough for the test command lines: spaces separate, double quotes group.
    private static string[] SplitCommandLine(string commandLine)
    {
        var args = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        foreach (var c in commandLine)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == ' ' && !quoted)
            {
                if (current.Length > 0)
                {
                    args.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            args.Add(current.ToString());
        }

        return [.. args];
    }
}

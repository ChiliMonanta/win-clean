using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace WinClean.Core.Repair;

/// <summary>
/// Runs repair commands and reports their output as events. Needs administrator rights for the real commands.
/// A running command is never stopped halfway: interrupting DISM or sfc can leave Windows in a worse state.
/// </summary>
public sealed partial class RepairRunner
{
    /// <summary>How long to wait for chkdsk's yes/no question before giving up and answering nothing.</summary>
    public TimeSpan QuestionTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Runs the steps in order. Between steps, <paramref name="shouldStop"/> is asked whether to go on.</summary>
    public async Task<IReadOnlyList<RepairStepResult>> RunAsync(
        IEnumerable<RepairStep> steps, Action<RepairEvent> onEvent, Func<bool>? shouldStop = null)
    {
        var results = new List<RepairStepResult>();
        foreach (var step in RepairSteps.InRunOrder(steps))
        {
            if (shouldStop?.Invoke() == true)
            {
                onEvent(new RepairEvent(RepairEventType.Stopped, step.Id));
                break;
            }

            results.Add(await RunStepAsync(step, onEvent));
        }

        return results;
    }

    public async Task<RepairStepResult> RunStepAsync(RepairStep step, Action<RepairEvent> onEvent)
    {
        var gate = new object();
        var output = new List<string>();
        var answered = false;

        void Emit(RepairEvent e)
        {
            lock (gate)
            {
                onEvent(e);
            }
        }

        Emit(new RepairEvent(RepairEventType.StepStarted, step.Id, step.CommandText));

        var startInfo = new ProcessStartInfo(step.FileName, step.Arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            WorkingDirectory = Environment.SystemDirectory,
        };

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            process = null;
            Emit(new RepairEvent(RepairEventType.Output, step.Id, ex.Message));
        }

        if (process is null)
        {
            var failed = new RepairStepResult(step.Kind, -1, RepairOutcome.Failed, $"{step.Name}: the command could not be started.");
            Emit(Finished(step, failed));
            return failed;
        }

        using (process)
        {
            var input = process.StandardInput;
            var inputClosed = false;

            void CloseInput()
            {
                lock (gate)
                {
                    if (inputClosed)
                    {
                        return;
                    }

                    inputClosed = true;
                    try
                    {
                        input.Close();
                    }
                    catch (IOException)
                    {
                        // The process has already exited.
                    }
                }
            }

            void Answer(string pendingText)
            {
                if (!step.AnswerYes || answered || AnswerFor(pendingText) is not { } yes)
                {
                    return;
                }

                lock (gate)
                {
                    if (answered || inputClosed)
                    {
                        return;
                    }

                    answered = true;
                    try
                    {
                        // chkdsk asks in the Windows language, e.g. (Y/N) or (J/N), so answer with the letter it offers.
                        input.Write(yes + "\r\n");
                        input.Flush();
                    }
                    catch (IOException)
                    {
                        // The process has already exited.
                    }
                }

                CloseInput();
            }

            void Handle(IReadOnlyList<OutputLine> lines)
            {
                foreach (var line in lines)
                {
                    var percent = RepairResultInterpreter.TryParsePercent(line.Text);
                    if (!line.IsProgress)
                    {
                        lock (gate)
                        {
                            output.Add(line.Text);
                        }

                        Emit(new RepairEvent(RepairEventType.Output, step.Id, line.Text));
                    }

                    if (percent is { } p)
                    {
                        Emit(new RepairEvent(RepairEventType.Progress, step.Id, Percent: p));
                    }
                }
            }

            async Task ReadAsync(Stream stream, bool watchForQuestion)
            {
                var decoder = new ConsoleOutputDecoder();
                var buffer = new byte[4096];
                int read;
                while ((read = await stream.ReadAsync(buffer)) > 0)
                {
                    Handle(decoder.Feed(buffer.AsSpan(0, read)));
                    if (watchForQuestion)
                    {
                        Answer(decoder.PendingText);
                    }
                }

                Handle(decoder.Finish());
            }

            if (!step.AnswerYes)
            {
                // Nothing to answer, so make sure no command can sit waiting for input.
                CloseInput();
            }
            else
            {
                _ = Task.Delay(QuestionTimeout).ContinueWith(_ => CloseInput(), TaskScheduler.Default);
            }

            var stdout = Task.Run(() => ReadAsync(process.StandardOutput.BaseStream, watchForQuestion: true));
            var stderr = Task.Run(() => ReadAsync(process.StandardError.BaseStream, watchForQuestion: false));
            await Task.WhenAll(stdout, stderr);
            await process.WaitForExitAsync();
            CloseInput();

            List<string> lines;
            lock (gate)
            {
                lines = [.. output];
            }

            var result = RepairResultInterpreter.Interpret(step.Kind, process.ExitCode, lines, fixScheduled: answered);
            Emit(Finished(step, result));
            return result;
        }
    }

    /// <summary>The "yes" letter from a question that ends like "(Y/N)" or "(J/N)?". Null if the text is not such a question.</summary>
    public static string? AnswerFor(string text)
    {
        var match = QuestionPattern().Match(text);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static RepairEvent Finished(RepairStep step, RepairStepResult result) =>
        new(RepairEventType.StepFinished, step.Id, result.Summary, ExitCode: result.ExitCode, Outcome: result.Outcome);

    [GeneratedRegex(@"\(\s*(\p{L})\s*/\s*\p{L}\s*\)\s*\??\s*$")]
    private static partial Regex QuestionPattern();
}

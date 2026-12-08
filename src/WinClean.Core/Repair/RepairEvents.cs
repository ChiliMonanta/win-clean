using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinClean.Core.Repair;

public enum RepairEventType
{
    StepStarted,
    Output,
    Progress,
    StepFinished,

    /// <summary>The remaining steps were skipped because the user pressed Stop.</summary>
    Stopped,

    Error,

    /// <summary>The last event of a run.</summary>
    Finished,
}

/// <summary>Something that happened during a repair run.</summary>
/// <param name="Text">Output line, error message, or for <see cref="RepairEventType.StepFinished"/> the summary.</param>
public sealed record RepairEvent(
    RepairEventType Type,
    string? StepId = null,
    string? Text = null,
    double? Percent = null,
    int? ExitCode = null,
    RepairOutcome? Outcome = null);

/// <summary>
/// The elevated repair process cannot send its output straight back to the app, so it writes
/// one JSON event per line to a file that the app reads as it grows.
/// </summary>
public static class RepairEventFile
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The file whose presence asks the elevated process to skip the remaining steps.</summary>
    public static string StopFilePath(string eventsPath) => eventsPath + ".stop";

    public static string Serialize(RepairEvent e) => JsonSerializer.Serialize(e, JsonOptions);

    public static RepairEvent? Deserialize(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<RepairEvent>(line, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Appends events to the event file. Safe to call from several threads.</summary>
public sealed class RepairEventWriter : IDisposable
{
    private readonly object _gate = new();
    private readonly StreamWriter _writer;

    public RepairEventWriter(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
    }

    public void Write(RepairEvent e)
    {
        lock (_gate)
        {
            _writer.Write(RepairEventFile.Serialize(e));
            _writer.Write('\n');
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer.Dispose();
        }
    }
}

/// <summary>Reads the events that have been added to the event file since the last call.</summary>
public sealed class RepairEventReader(string path)
{
    private readonly List<byte> _partialLine = [];
    private long _position;

    public string Path { get; } = path;

    public IReadOnlyList<RepairEvent> ReadNew()
    {
        byte[] bytes;
        try
        {
            using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length <= _position)
            {
                return [];
            }

            stream.Seek(_position, SeekOrigin.Begin);
            bytes = new byte[stream.Length - _position];
            stream.ReadExactly(bytes);
            _position += bytes.Length;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or IOException)
        {
            return [];
        }

        var events = new List<RepairEvent>();
        foreach (var b in bytes)
        {
            if (b != (byte)'\n')
            {
                _partialLine.Add(b);
                continue;
            }

            var line = Encoding.UTF8.GetString(_partialLine.ToArray());
            _partialLine.Clear();
            if (RepairEventFile.Deserialize(line) is { } e)
            {
                events.Add(e);
            }
        }

        return events;
    }
}

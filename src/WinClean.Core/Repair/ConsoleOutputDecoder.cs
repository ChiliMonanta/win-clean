using System.Runtime.InteropServices;
using System.Text;

namespace WinClean.Core.Repair;

/// <summary>A piece of console output.</summary>
/// <param name="Text">The text, without line endings.</param>
/// <param name="IsProgress">
/// True for a line that ended with a lone carriage return. Console tools use that to redraw a progress line in place,
/// so the next piece of text replaces it.
/// </param>
public readonly record struct OutputLine(string Text, bool IsProgress);

/// <summary>
/// Turns the raw bytes from a Windows console tool into lines. chkdsk and DISM write in the OEM code page,
/// while sfc writes UTF-16 when its output is redirected; the decoder looks at the first bytes to tell them apart.
/// </summary>
public sealed class ConsoleOutputDecoder
{
    private const int DetectionBytes = 64;

    private readonly Encoding _narrowEncoding;
    private readonly List<byte> _pending = [];
    private readonly StringBuilder _line = new();
    private readonly char[] _chars = new char[4096];
    private Decoder? _decoder;
    private bool _pendingCarriageReturn;

    static ConsoleOutputDecoder()
    {
        // OEM code pages such as 850 and 437 are not built into .NET.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <param name="narrowEncoding">Encoding for output that is not UTF-16. Defaults to the system's OEM code page.</param>
    public ConsoleOutputDecoder(Encoding? narrowEncoding = null)
    {
        _narrowEncoding = narrowEncoding ?? OemEncoding();
    }

    /// <summary>The encoding that was detected, or null if too few bytes have arrived to tell.</summary>
    public Encoding? DetectedEncoding { get; private set; }

    /// <summary>Text after the last line ending, such as a question that waits for an answer.</summary>
    public string PendingText => _pendingCarriageReturn ? string.Empty : _line.ToString();

    public IReadOnlyList<OutputLine> Feed(ReadOnlySpan<byte> bytes)
    {
        var result = new List<OutputLine>();
        if (_decoder is null)
        {
            _pending.AddRange(bytes);
            if (_pending.Count < DetectionBytes)
            {
                return result;
            }

            StartDecoding(result);
            return result;
        }

        Decode(bytes, flush: false, result);
        return result;
    }

    /// <summary>Call when the stream has ended. Returns the last line if it had no line ending.</summary>
    public IReadOnlyList<OutputLine> Finish()
    {
        var result = new List<OutputLine>();
        if (_decoder is null)
        {
            StartDecoding(result);
        }

        Decode([], flush: true, result);
        if (_line.Length > 0)
        {
            result.Add(new OutputLine(_line.ToString(), IsProgress: _pendingCarriageReturn));
            _line.Clear();
        }

        _pendingCarriageReturn = false;
        return result;
    }

    /// <summary>
    /// UTF-16 text from console tools is almost all ASCII, so every second byte is zero.
    /// Narrow code pages never contain zero bytes in text.
    /// </summary>
    public static bool LooksLikeUtf16(ReadOnlySpan<byte> start)
    {
        if (start.Length >= 2 && start[0] == 0xFF && start[1] == 0xFE)
        {
            return true;
        }

        var pairs = start.Length / 2;
        if (pairs == 0)
        {
            return false;
        }

        var zeroHighBytes = 0;
        for (var i = 1; i < pairs * 2; i += 2)
        {
            if (start[i] == 0)
            {
                zeroHighBytes++;
            }
        }

        return zeroHighBytes * 10 >= pairs * 3;
    }

    private void StartDecoding(List<OutputLine> result)
    {
        var bytes = _pending.ToArray();
        _pending.Clear();

        var encoding = LooksLikeUtf16(bytes) ? new UnicodeEncoding(bigEndian: false, byteOrderMark: false) : _narrowEncoding;
        DetectedEncoding = encoding;
        _decoder = encoding.GetDecoder();

        var start = encoding is UnicodeEncoding && bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE ? 2 : 0;
        Decode(bytes.AsSpan(start), flush: false, result);
    }

    private void Decode(ReadOnlySpan<byte> bytes, bool flush, List<OutputLine> result)
    {
        var decoder = _decoder!;
        var completed = false;
        while (!completed)
        {
            decoder.Convert(bytes, _chars, flush, out var bytesUsed, out var charsUsed, out completed);
            bytes = bytes[bytesUsed..];
            Split(_chars.AsSpan(0, charsUsed), result);
            if (bytesUsed == 0 && charsUsed == 0)
            {
                break;
            }
        }
    }

    private void Split(ReadOnlySpan<char> chars, List<OutputLine> result)
    {
        foreach (var c in chars)
        {
            switch (c)
            {
                case '\n':
                    result.Add(new OutputLine(_line.ToString(), IsProgress: false));
                    _line.Clear();
                    _pendingCarriageReturn = false;
                    break;

                case '\r':
                    // Wait for the next character: "\r\n" (and "\r\r\n", which sfc writes) ends a line,
                    // anything else means the line is redrawn.
                    _pendingCarriageReturn = true;
                    break;

                case '\0':
                    break;

                default:
                    if (_pendingCarriageReturn)
                    {
                        if (_line.Length > 0)
                        {
                            result.Add(new OutputLine(_line.ToString(), IsProgress: true));
                            _line.Clear();
                        }

                        _pendingCarriageReturn = false;
                    }

                    _line.Append(c);
                    break;
            }
        }
    }

    private static Encoding OemEncoding()
    {
        try
        {
            return OperatingSystem.IsWindows() ? Encoding.GetEncoding((int)GetOEMCP()) : Encoding.UTF8;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return Encoding.GetEncoding(850);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();
}

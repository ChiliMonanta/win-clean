using System.Globalization;

namespace WinClean.Core;

public static class SizeFormatter
{
    /// <summary>The culture used for numbers shown in the app and the CLI.</summary>
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Formats bytes as e.g. "1.25 GB" or "340 KB".</summary>
    public static string Format(long bytes, CultureInfo? culture = null)
    {
        var c = culture ?? Culture;
        const double kb = 1024;
        const double mb = kb * 1024;
        const double gb = mb * 1024;
        const double tb = gb * 1024;

        return bytes switch
        {
            >= (long)tb => (bytes / tb).ToString("0.00", c) + " TB",
            >= (long)gb => (bytes / gb).ToString("0.00", c) + " GB",
            >= (long)mb => (bytes / mb).ToString("0.0", c) + " MB",
            >= (long)kb => (bytes / kb).ToString("0", c) + " KB",
            _ => bytes.ToString(c) + " B",
        };
    }
}

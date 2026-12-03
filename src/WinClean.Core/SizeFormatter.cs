using System.Globalization;

namespace WinClean.Core;

public static class SizeFormatter
{
    private static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");

    /// <summary>Formaterar byte som t.ex. "1,25 GB" eller "340 KB".</summary>
    public static string Format(long bytes, CultureInfo? culture = null)
    {
        var c = culture ?? Swedish;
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

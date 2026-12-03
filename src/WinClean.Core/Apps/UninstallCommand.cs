using System.Text.RegularExpressions;

namespace WinClean.Core.Apps;

/// <summary>An UninstallString split into the program to start and its arguments.</summary>
public sealed record UninstallCommand(string FileName, string Arguments)
{
    /// <summary>
    /// Splits an UninstallString. A quoted path is taken as is; an unquoted one is matched up to ".exe".
    /// MSI entries written as "MsiExec.exe /I{GUID}" are turned into "/X{GUID}", which uninstalls instead of repairs.
    /// </summary>
    public static UninstallCommand? Parse(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var text = command.Trim();
        string fileName;
        string arguments;

        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            if (end < 0)
            {
                return null;
            }

            fileName = text[1..end];
            arguments = text[(end + 1)..].Trim();
        }
        else
        {
            var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe >= 0)
            {
                fileName = text[..(exe + 4)];
                arguments = text[(exe + 4)..].Trim();
            }
            else
            {
                var space = text.IndexOf(' ');
                fileName = space < 0 ? text : text[..space];
                arguments = space < 0 ? string.Empty : text[(space + 1)..].Trim();
            }
        }

        if (Path.GetFileName(fileName).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(fileName).Equals("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            arguments = Regex.Replace(arguments, @"(?<=^|\s)/I(?=\s*\{)", "/X", RegexOptions.IgnoreCase);
        }

        return fileName.Length == 0 ? null : new UninstallCommand(fileName, arguments);
    }
}

using System.Diagnostics;

namespace WinClean.Core.Cleanup;

public static class ProcessCheck
{
    /// <summary>True if the category belongs to a program (e.g. a browser) that is running right now.</summary>
    public static bool IsRunning(CleanupCategory category) =>
        category.ProcessName is { } name && IsRunning(name);

    public static bool IsRunning(string processName)
    {
        var processes = Process.GetProcessesByName(processName);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }
}

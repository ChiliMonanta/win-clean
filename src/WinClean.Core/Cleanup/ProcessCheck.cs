using System.Diagnostics;

namespace WinClean.Core.Cleanup;

public static class ProcessCheck
{
    /// <summary>Sant om kategorin hör till ett program (t.ex. en webbläsare) som är igång just nu.</summary>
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

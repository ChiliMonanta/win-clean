using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using WinClean.Core.Cleanup;

namespace WinClean.App.Services;

/// <summary>What the app needs to know about its environment. An interface so it can be replaced in tests.</summary>
public interface IAppEnvironment
{
    bool IsAdministrator { get; }

    bool IsRunning(CleanupCategory category);

    /// <summary>Restarts the app as administrator. False if the user said no in the UAC prompt.</summary>
    bool RestartAsAdministrator();

    /// <summary>Opens a folder in File Explorer, or shows a file selected in its folder.</summary>
    void OpenInExplorer(string path);
}

public sealed class AppEnvironment : IAppEnvironment
{
    public bool IsAdministrator => Environment.IsPrivilegedProcess;

    public bool IsRunning(CleanupCategory category) => ProcessCheck.IsRunning(category);

    public bool RestartAsAdministrator()
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
            });
        }
        catch (Win32Exception)
        {
            // The user pressed No in the UAC prompt.
            return false;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }

        return true;
    }

    public void OpenInExplorer(string path)
    {
        var arguments = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\"";
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            // File Explorer could not be started; nothing more to do.
        }
    }
}

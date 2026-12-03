using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using WinClean.Core.Apps;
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

    /// <summary>Opens Windows Settings > Apps, where Store apps are uninstalled.</summary>
    void OpenWindowsAppSettings();

    /// <summary>
    /// Starts a program's own uninstaller and waits for it to exit.
    /// False if it could not be started (for example if the user said no in the UAC prompt).
    /// </summary>
    Task<bool> RunUninstallerAsync(UninstallCommand command, CancellationToken ct = default);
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

    public void OpenWindowsAppSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            // Settings could not be opened; nothing more to do.
        }
    }

    public async Task<bool> RunUninstallerAsync(UninstallCommand command, CancellationToken ct = default)
    {
        Process? process;
        try
        {
            // ShellExecute lets the uninstaller ask for administrator rights itself.
            process = Process.Start(new ProcessStartInfo(command.FileName, command.Arguments) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }

        if (process is null)
        {
            return true;
        }

        using (process)
        {
            try
            {
                await process.WaitForExitAsync(ct);
            }
            catch (InvalidOperationException)
            {
                // The process could not be watched; treat it as started.
            }
        }

        return true;
    }
}

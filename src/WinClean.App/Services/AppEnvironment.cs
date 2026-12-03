using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using WinClean.Core.Cleanup;

namespace WinClean.App.Services;

/// <summary>Det appen behöver veta om omgivningen. Ett gränssnitt så att det går att byta ut i tester.</summary>
public interface IAppEnvironment
{
    bool IsAdministrator { get; }

    bool IsRunning(CleanupCategory category);

    /// <summary>Startar om appen som administratör. Falskt om användaren sa nej i UAC-rutan.</summary>
    bool RestartAsAdministrator();

    /// <summary>Öppnar en mapp i Utforskaren, eller visar en fil markerad i sin mapp.</summary>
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
            // Användaren tryckte Nej i UAC-rutan.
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
            // Utforskaren gick inte att starta; inget mer att göra.
        }
    }
}

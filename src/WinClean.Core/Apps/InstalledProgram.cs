namespace WinClean.Core.Apps;

/// <summary>A program listed under Windows' Uninstall registry keys.</summary>
/// <param name="Id">The registry key name, unique within its hive and view.</param>
/// <param name="Name">DisplayName.</param>
/// <param name="Publisher">Publisher, or empty.</param>
/// <param name="Version">DisplayVersion, or empty.</param>
/// <param name="SizeBytes">EstimatedSize converted to bytes, or null when the program does not report it.</param>
/// <param name="InstallDate">InstallDate, or null when missing or unreadable.</param>
/// <param name="InstallLocation">InstallLocation, or null when missing.</param>
/// <param name="UninstallCommand">UninstallString, or null when the program cannot be uninstalled this way.</param>
/// <param name="Scope">Whether the program is installed for all users or only the current user.</param>
public sealed record InstalledProgram(
    string Id,
    string Name,
    string Publisher,
    string Version,
    long? SizeBytes,
    DateOnly? InstallDate,
    string? InstallLocation,
    string? UninstallCommand,
    InstallScope Scope)
{
    public bool CanUninstall => !string.IsNullOrWhiteSpace(UninstallCommand);
}

public enum InstallScope
{
    AllUsers,
    CurrentUser,
}

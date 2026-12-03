namespace WinClean.Core;

public static class AppPaths
{
    /// <summary>%LOCALAPPDATA%\WinClean</summary>
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinClean");

    /// <summary>%LOCALAPPDATA%\WinClean\logs</summary>
    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");
}

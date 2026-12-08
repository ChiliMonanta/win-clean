using Avalonia;
using WinClean.Core.Repair;

namespace WinClean.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Started again through UAC by the Repair page: run the repair commands without a window, then exit.
        if (RepairWorker.IsWorkerCall(args))
        {
            return RepairWorker.Run(args);
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Also used by the XAML previewer in VS Code.
    // Only the Windows part of Avalonia, so no Linux packages are pulled in.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseWin32()
            .UseSkia()
            .LogToTrace();
}

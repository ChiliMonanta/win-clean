using Avalonia;

namespace WinClean.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Används även av förhandsvisningen i VS Code.
    // Bara Windows-delen av Avalonia, så att inga Linux-paket följer med.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseWin32()
            .UseSkia()
            .LogToTrace();
}

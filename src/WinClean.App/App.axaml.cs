using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using WinClean.App.Services;
using WinClean.App.ViewModels;
using WinClean.App.Views;
using WinClean.Core.Apps;
using WinClean.Core.Cleanup;
using WinClean.Core.IO;
using WinClean.Core.Safety;
using WinClean.Core.Settings;

namespace WinClean.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var services = ConfigureServices(window);

            var settingsStore = services.GetRequiredService<SettingsStore>();
            var settings = services.GetRequiredService<AppSettings>();
            var mainViewModel = services.GetRequiredService<MainWindowViewModel>();

            window.DataContext = mainViewModel;
            window.Width = settings.WindowWidth;
            window.Height = settings.WindowHeight;
            window.Closing += (_, _) =>
            {
                settings.WindowWidth = window.Width;
                settings.WindowHeight = window.Height;
                mainViewModel.Clean.ApplyToSettings(settings);
                TrySave(settingsStore, settings);
            };
            window.Opened += async (_, _) => await mainViewModel.Clean.ScanCommand.ExecuteAsync(null);

            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static ServiceProvider ConfigureServices(MainWindow window)
    {
        var settingsStore = SettingsStore.CreateDefault();
        var categories = CategoryProvider.GetDefaultCategories();

        var services = new ServiceCollection();
        services.AddSingleton(settingsStore);
        services.AddSingleton(settingsStore.Load());
        services.AddSingleton(categories);
        services.AddSingleton(TempCleaner.CreateDefault(categories));
        services.AddSingleton(CleanupLog.CreateDefault());
        services.AddSingleton<IDialogService>(new DialogService(() => window));
        services.AddSingleton<IAppEnvironment, AppEnvironment>();
        services.AddSingleton<IRecycleBinMover, ShellRecycleBinMover>();
        services.AddSingleton(RecycleGuard.CreateDefault());
        services.AddSingleton(InstalledProgramReader.CreateDefault());
        services.AddSingleton(new WingetClient());
        services.AddSingleton<IRepairService, ElevatedRepairService>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<ComponentCleanupViewModel>();
        services.AddSingleton<CleanViewModel>();
        services.AddSingleton<AppsViewModel>();
        services.AddSingleton<DiskAnalysisViewModel>();
        services.AddSingleton<RepairViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        return services.BuildServiceProvider();
    }

    private static void TrySave(SettingsStore store, AppSettings settings)
    {
        try
        {
            store.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Settings are not critical; the next start uses the defaults.
        }
    }
}

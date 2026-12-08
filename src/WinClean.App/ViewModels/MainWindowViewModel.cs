using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinClean.App.Services;

namespace WinClean.App.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    public MainWindowViewModel(
        CleanViewModel clean,
        DiskAnalysisViewModel diskAnalysis,
        AppsViewModel apps,
        RepairViewModel repair,
        NavigationService navigation)
    {
        Clean = clean;
        Pages =
        [
            clean,
            diskAnalysis,
            apps,
            repair,
        ];
        _selectedPage = clean;

        navigation.ProgramRequested += async (_, program) =>
        {
            SelectedPage = apps;
            await apps.SelectAsync(program);
        };
    }

    public CleanViewModel Clean { get; }

    public ObservableCollection<PageViewModel> Pages { get; }

    [ObservableProperty]
    private PageViewModel _selectedPage;
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WinClean.App.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    public MainWindowViewModel(CleanViewModel clean, DiskAnalysisViewModel diskAnalysis)
    {
        Clean = clean;
        Pages =
        [
            clean,
            diskAnalysis,
            new PlaceholderViewModel("Apps", "The list of installed programs comes in milestone 4."),
        ];
        _selectedPage = clean;
    }

    public CleanViewModel Clean { get; }

    public ObservableCollection<PageViewModel> Pages { get; }

    [ObservableProperty]
    private PageViewModel _selectedPage;
}

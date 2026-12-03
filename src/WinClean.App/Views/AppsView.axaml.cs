using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using WinClean.App.ViewModels;

namespace WinClean.App.Views;

public partial class AppsView : UserControl
{
    private AppsViewModel? _viewModel;

    public AppsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as AppsViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _ = _viewModel.EnsureLoadedAsync();
            ScrollToSelected();
        }
    }

    // When another page asks to show a program, scroll it into view.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppsViewModel.SelectedProgram))
        {
            ScrollToSelected();
        }
    }

    private void ScrollToSelected()
    {
        if (_viewModel?.SelectedProgram is { } selected)
        {
            Dispatcher.UIThread.Post(() => ProgramList.ScrollIntoView(selected), DispatcherPriority.Background);
        }
    }
}

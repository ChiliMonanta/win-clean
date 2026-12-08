using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using WinClean.App.ViewModels;

namespace WinClean.App.Views;

public partial class RepairView : UserControl
{
    private RepairViewModel? _viewModel;

    public RepairView()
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

        _viewModel = DataContext as RepairViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            ScrollToEnd();
        }
    }

    // Keep the newest output in view, like a console window.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RepairViewModel.LogText))
        {
            ScrollToEnd();
        }
    }

    private void ScrollToEnd() =>
        Dispatcher.UIThread.Post(() => LogBox.CaretIndex = LogBox.Text?.Length ?? 0, DispatcherPriority.Background);
}

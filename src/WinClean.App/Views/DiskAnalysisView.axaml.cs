using Avalonia.Controls;
using Avalonia.Input;
using WinClean.App.ViewModels;

namespace WinClean.App.Views;

public partial class DiskAnalysisView : UserControl
{
    public DiskAnalysisView()
    {
        InitializeComponent();
    }

    private void OnEntryDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is DiskAnalysisViewModel vm && sender is ListBox { SelectedItem: FolderEntryViewModel entry })
        {
            vm.Enter(entry);
        }
    }

    private void OnEntryKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not DiskAnalysisViewModel vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter when sender is ListBox { SelectedItem: FolderEntryViewModel entry }:
                vm.Enter(entry);
                e.Handled = true;
                break;
            case Key.Back when vm.UpCommand.CanExecute(null):
                vm.UpCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}

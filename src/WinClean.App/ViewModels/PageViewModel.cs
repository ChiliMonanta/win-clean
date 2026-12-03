using CommunityToolkit.Mvvm.ComponentModel;

namespace WinClean.App.ViewModels;

/// <summary>A page in the navigation on the left.</summary>
public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }
}

using CommunityToolkit.Mvvm.ComponentModel;

namespace WinClean.App.ViewModels;

/// <summary>A page in the navigation on the left.</summary>
public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }
}

/// <summary>Placeholder for pages that come in later milestones.</summary>
public sealed class PlaceholderViewModel(string title, string message) : PageViewModel
{
    public override string Title { get; } = title;

    public string Message { get; } = message;
}

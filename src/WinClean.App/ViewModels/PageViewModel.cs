using CommunityToolkit.Mvvm.ComponentModel;

namespace WinClean.App.ViewModels;

/// <summary>En sida i navigeringen till vänster.</summary>
public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }
}

/// <summary>Platshållare för sidor som kommer i senare milstolpar.</summary>
public sealed class PlaceholderViewModel(string title, string message) : PageViewModel
{
    public override string Title { get; } = title;

    public string Message { get; } = message;
}

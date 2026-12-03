using CommunityToolkit.Mvvm.ComponentModel;
using WinClean.Core.Cleanup;

namespace WinClean.App.ViewModels;

/// <summary>En rad i listan på sidan Rensa.</summary>
public partial class CategoryItemViewModel : ObservableObject
{
    public CategoryItemViewModel(CleanupCategory category, bool isEnabled, string note, bool isSelected)
    {
        Category = category;
        IsEnabled = isEnabled;
        Note = note;
        IsSelected = isEnabled && isSelected;
    }

    public event EventHandler? SelectionChanged;

    public CleanupCategory Category { get; }

    public string Name => Category.Name;

    public bool IsEnabled { get; }

    public string Note { get; }

    public bool HasNote => Note.Length > 0;

    public long Bytes { get; set; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private string _sizeText = "–";

    [ObservableProperty]
    private string _resultText = string.Empty;

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this, EventArgs.Empty);
}

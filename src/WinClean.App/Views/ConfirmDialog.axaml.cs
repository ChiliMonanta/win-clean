using Avalonia.Controls;

namespace WinClean.App.Views;

public partial class ConfirmDialog : Window
{
    // Krävs av XAML-förhandsvisningen.
    public ConfirmDialog()
        : this("Bekräfta", "Förhandsvisning", "OK", null)
    {
    }

    public ConfirmDialog(string title, string message, string confirmText, string? optionText)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmText;

        if (optionText is not null)
        {
            OptionText.Text = optionText;
            OptionBox.IsVisible = true;
        }

        ConfirmButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
    }

    public bool OptionChecked => OptionBox.IsChecked == true;
}

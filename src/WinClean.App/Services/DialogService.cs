using Avalonia.Controls;
using WinClean.App.Views;

namespace WinClean.App.Services;

/// <summary>Svar från en bekräftelsedialog.</summary>
/// <param name="Confirmed">Användaren valde att fortsätta.</param>
/// <param name="OptionChecked">Det extra valet i dialogen var ikryssat.</param>
public sealed record ConfirmResult(bool Confirmed, bool OptionChecked);

public interface IDialogService
{
    Task<ConfirmResult> ConfirmAsync(string title, string message, string confirmText, string? optionText = null);
}

public sealed class DialogService(Func<Window?> owner) : IDialogService
{
    public async Task<ConfirmResult> ConfirmAsync(
        string title, string message, string confirmText, string? optionText = null)
    {
        var dialog = new ConfirmDialog(title, message, confirmText, optionText);
        var window = owner();
        if (window is null)
        {
            return new ConfirmResult(false, false);
        }

        var confirmed = await dialog.ShowDialog<bool>(window);
        return new ConfirmResult(confirmed, dialog.OptionChecked);
    }
}

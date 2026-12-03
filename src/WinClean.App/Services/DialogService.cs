using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WinClean.App.Views;

namespace WinClean.App.Services;

/// <summary>Svar från en bekräftelsedialog.</summary>
/// <param name="Confirmed">Användaren valde att fortsätta.</param>
/// <param name="OptionChecked">Det extra valet i dialogen var ikryssat.</param>
public sealed record ConfirmResult(bool Confirmed, bool OptionChecked);

/// <summary>Dialoger och annat som kräver huvudfönstret.</summary>
public interface IDialogService
{
    Task<ConfirmResult> ConfirmAsync(string title, string message, string confirmText, string? optionText = null);

    /// <summary>Låter användaren välja en mapp. Null om dialogen avbröts.</summary>
    Task<string?> PickFolderAsync(string title);

    Task CopyTextAsync(string text);
}

public sealed class DialogService(Func<Window?> owner) : IDialogService
{
    public async Task<ConfirmResult> ConfirmAsync(
        string title, string message, string confirmText, string? optionText = null)
    {
        var window = owner();
        if (window is null)
        {
            return new ConfirmResult(false, false);
        }

        var dialog = new ConfirmDialog(title, message, confirmText, optionText);
        var confirmed = await dialog.ShowDialog<bool>(window);
        return new ConfirmResult(confirmed, dialog.OptionChecked);
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var window = owner();
        if (window is null)
        {
            return null;
        }

        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task CopyTextAsync(string text)
    {
        var clipboard = owner()?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(text);
        }
    }
}

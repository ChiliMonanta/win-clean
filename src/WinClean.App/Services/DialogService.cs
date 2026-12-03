using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WinClean.App.Views;

namespace WinClean.App.Services;

/// <summary>Answer from a confirmation dialog.</summary>
/// <param name="Confirmed">The user chose to continue.</param>
/// <param name="OptionChecked">The extra option in the dialog was checked.</param>
public sealed record ConfirmResult(bool Confirmed, bool OptionChecked);

/// <summary>Dialogs and other things that need the main window.</summary>
public interface IDialogService
{
    Task<ConfirmResult> ConfirmAsync(string title, string message, string confirmText, string? optionText = null);

    /// <summary>Lets the user pick a folder. Null if the dialog was cancelled.</summary>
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

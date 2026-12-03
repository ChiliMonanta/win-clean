using WinClean.Core.Apps;

namespace WinClean.App.Services;

/// <summary>Lets one page ask the main window to show another page.</summary>
public sealed class NavigationService
{
    /// <summary>Raised when a page wants the Apps page to show a specific program.</summary>
    public event EventHandler<InstalledProgram>? ProgramRequested;

    public void ShowProgram(InstalledProgram program) => ProgramRequested?.Invoke(this, program);
}

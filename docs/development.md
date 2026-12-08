# Development

[Back to the front page](../README.md)

## Language

WinClean is English only: the app, the console program, the code, the comments and the documentation. There are no translations, and new text should be written in English.

## Status

| Milestone | Contents | Status |
| --- | --- | --- |
| 1. Core | Scanning, cleaning, safety rules, tests, console program | Done |
| 2. Clean view | Avalonia app with the Clean view | Done |
| 3. Disk analysis | Folder list with bars, cancellable scan, largest files | Done |
| 4. Apps and delivery | Installed programs, uninstall, folder-to-program link, single-file exe | Done |
| 5. Repair | Repair page and `winclean repair`: chkdsk, DISM and sfc with administrator rights only for the commands | Done |
| 6. More space and updates | Windows Update downloads, DISM component cleanup on the Clean page, winget updates on the Apps page | Done |

## Projects

```
src/WinClean.App     The Avalonia app (MVVM).
src/WinClean.Core    Logic: cleaning, disk analysis, repair, safety rules. No UI.
src/WinClean.Cli     The console program.
tests/WinClean.Tests xUnit tests.
```

Requires the .NET 10 SDK. Developed in VS Code with C# Dev Kit.

## Build and test

```
dotnet build WinClean.slnx
dotnet test WinClean.slnx
```

Run the app locally with `dotnet run --project src/WinClean.App`.

GitHub Actions builds and tests on Windows on every push. Ready-made `WinClean.exe` (the app) and `winclean.exe` (the console program) can be downloaded from the Actions tab.

## Making a release

1. Bump `<Version>` in `Directory.Build.props`, e.g. to `0.4.0`.
2. Add `release-notes/v0.4.0.md` with what is new.
3. Push to `main`.

The `Release` workflow tests, builds both programs, creates the tag `v0.4.0` and publishes the release with the files and `SHA256SUMS.txt`. You can also push a tag directly (`git tag v0.4.0 && git push origin v0.4.0`). If the release already exists, nothing happens.

## Safety rules

- Only files inside the categories' own folders can be removed. Everything else is stopped by `SafetyGuard`.
- Windows, Program Files, Documents, Desktop, Pictures, OneDrive and similar are protected.
- Links and junctions are never followed.
- Files changed in the last 24 hours are kept by default.
- For browsers, only cache folders are cleaned, never cookies, history or passwords.
- Every cleanup is logged in `%LOCALAPPDATA%\WinClean\logs`.
- Programs are uninstalled with their own uninstaller, never by deleting their folders.
- Repair runs only chkdsk, DISM and sfc from the Windows system folder, with fixed arguments. The elevated process accepts nothing else.
- Old Windows components are removed by DISM (`/StartComponentCleanup`, never `/ResetBase`), not by deleting files in WinSxS.

## How Repair works

The Repair page runs Windows' own repair commands, in this order:

| Step | Command | What it does |
| --- | --- | --- |
| Check the disk | `chkdsk C: /scan` | Looks for file system errors while Windows runs. Changes nothing. |
| Repair the Windows image | `DISM /Online /Cleanup-Image /RestoreHealth` | Repairs the store that sfc takes its spare files from. Needs internet. |
| Check system files | `sfc /scannow` | Replaces damaged Windows files. |
| Fix the disk at restart | `chkdsk C: /spotfix` | Only offered when the disk check found problems. Runs at the next restart. |

The same elevated worker runs `DISM /Online /Cleanup-Image /StartComponentCleanup` for the *Clean up old Windows components* card on the Clean page. The page compares free space on the system drive before and after to show how much was freed.

The app itself never runs as administrator for this. When a step starts, WinClean starts its own exe again through UAC with `--repair-worker`. That process runs only the fixed commands above and writes their output as JSON lines to `%LOCALAPPDATA%\WinClean\repair`, which the page reads as it grows.

- Output is decoded from the OEM code page, or from UTF-16 for sfc, and progress is read from the percentages the commands print.
- chkdsk asks a yes/no question before scheduling the fix. The answer is the letter the question offers, e.g. `J` on Swedish Windows.
- *Stop after this step* skips the remaining steps, but a command that has started is never interrupted, because stopping DISM or sfc halfway can leave Windows worse off.

## How updates work

The Apps page runs `winget upgrade` as the normal user and reads its table. The column names are translated, so columns are found from where the header words start (Name, Id, Version, Available, Source). An id that winget shortened with `…` cannot be updated on its own; *Update all* still covers it. Updates run `winget upgrade --id <id> --exact --silent`, and installers that need administrator rights ask for them themselves.

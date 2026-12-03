# WinClean

Cleans temp files on Windows and shows which folders take up the most space, so you can uninstall or move what you don't need.

## Language

WinClean is English only: the app, the console program, the code, the comments and the documentation. There are no translations, and new text should be written in English.

## Download

The latest version is under [Releases](../../releases/latest): `WinClean-<version>-win-x64.exe` is the app, `winclean-cli-<version>-win-x64.exe` is the console program. Both are standalone and need no installation.

The files are not signed, so Windows warns the first time. Choose *More info* and then *Run anyway*. Checksums are in `SHA256SUMS.txt`.

## Status

| Milestone | Contents | Status |
| --- | --- | --- |
| 1. Core | Scanning, cleaning, safety rules, tests, console program | Done |
| 2. Clean view | Avalonia app with the Clean view | Done |
| 3. Disk analysis | Folder list with bars, cancellable scan, largest files | Done |
| 4. Apps and delivery | Installed programs, uninstall, folder-to-program link, single-file exe | Done |

## Projects

```
src/WinClean.App     The Avalonia app (MVVM).
src/WinClean.Core    Logic: cleaning, disk analysis, safety rules. No UI.
src/WinClean.Cli     A simple console program for trying out the core.
tests/WinClean.Tests xUnit tests.
```

Requires the .NET 10 SDK. Developed in VS Code with C# Dev Kit.

## Build and test

```
dotnet build WinClean.slnx
dotnet test WinClean.slnx
```

GitHub Actions builds and tests on Windows on every push. Ready-made `WinClean.exe` (the app) and `winclean.exe` (the console program) can be downloaded from the Actions tab.

Run the app locally with `dotnet run --project src/WinClean.App`.

## Making a release

1. Bump `<Version>` in `Directory.Build.props`, e.g. to `0.2.0`.
2. Add `release-notes/v0.2.0.md` with what is new.
3. Push to `main`.

The `Release` workflow tests, builds both programs, creates the tag `v0.2.0` and publishes the release with the files. You can also push a tag directly (`git tag v0.2.0 && git push origin v0.2.0`). If the release already exists, nothing happens.

## Console program

```
winclean scan                        Show temp categories and their size
winclean clean --dry-run             Show what would be removed
winclean clean                       Clean the default categories
winclean clean user-temp --yes       Clean one category without asking
winclean analyze C:\Users --top 20   Largest folders and files
```

## Safety

- Only files inside the categories' own folders can be removed. Everything else is stopped by `SafetyGuard`.
- Windows, Program Files, Documents, Desktop, Pictures, OneDrive and similar are protected.
- Links and junctions are never followed.
- Files changed in the last 24 hours are kept by default.
- For browsers, only cache folders are cleaned, never cookies, history or passwords.
- Every cleanup is logged in `%LOCALAPPDATA%\WinClean\logs`.
- Programs are uninstalled with their own uninstaller, never by deleting their folders.

## License

MIT

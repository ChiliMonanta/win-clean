# WinClean

**Free up disk space and fix a misbehaving Windows PC, in one small app.**

WinClean removes temp files and browser caches, shows you exactly which folders and programs take up the space, and runs Windows' own repair tools for you. No installation, no ads, nothing running in the background.

![WinClean showing temp files and old Windows components to clean, with the size of each category](docs/images/clean-page.png)

## What it does

- **Clean** – Removes temp files, old Windows Update downloads, crash dumps, error reports, the thumbnail cache, browser caches (Edge, Chrome, Firefox) and the Recycle Bin. Shows the size of each before you choose, and can clean up old Windows components, which often frees several GB.
- **Disk analysis** – Scans a drive and lists the largest folders and files, so you can see where the space went.
- **Apps** – Lists installed programs by size, uninstalls them with their own uninstaller, and updates them with winget.
- **Repair** – Checks the disk and repairs damaged Windows files with `chkdsk`, `DISM` and `sfc`, one click each or all in order.

## Download

Get `WinClean-<version>-win-x64.exe` from [Releases](../../releases/latest) and start it. It needs no installation and runs on Windows 10 and 11.

The file is not signed, so Windows warns the first time: choose *More info* and then *Run anyway*.

## Safe by design

- Only known temp and cache folders are cleaned. Windows, Program Files and your documents, pictures and OneDrive are protected.
- Files changed in the last 24 hours are kept, and browsers lose only their cache, never cookies, history or passwords.
- The app runs as a normal user. Windows asks for administrator rights only when a repair starts, and only for that.
- Every cleanup is logged in `%LOCALAPPDATA%\WinClean\logs`.

## More

- [Console program](docs/console-program.md) – the same cleaning, analysis and repair from a terminal
- [Development](docs/development.md) – build, test, project layout and releases

WinClean is open source under the [MIT license](LICENSE).

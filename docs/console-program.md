# Console program

`winclean-cli-<version>-win-x64.exe` under [Releases](../../../releases/latest) does the same cleaning, analysis and repair from a terminal. Rename it to `winclean.exe` to use the commands below as written.

```
winclean scan                        Show temp categories and their size
winclean clean --dry-run             Show what would be removed
winclean clean                       Clean the default categories
winclean clean user-temp --yes       Clean one category without asking
winclean clean --min-age 48          Keep files changed in the last 48 hours
winclean analyze C:\Users --top 20   Largest folders and files
winclean repair                      Check the disk, repair the Windows image, check system files
winclean repair check-disk           Run one repair step
winclean repair fix-disk             Fix disk errors at the next restart
winclean repair cleanup-components   Remove old Windows components to free space
```

`winclean help` lists everything. `repair` and the *Windows temp* category need a terminal opened as administrator.

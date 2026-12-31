# Launcher bar

A slim bar on the left edge of a Windows 11 screen: folders and files you open often, plus
new downloads, the next meeting, a Harvest timer and the clipboard.

## Use

Put `LauncherBar.exe` somewhere permanent (for example `Documents\LauncherBar`) and run it.

- **Add:** drag folders or files between rows, or into empty space. **Reorder:** drag a row.
- **Remove:** right-click an item. The real file or folder isn't touched.
- **Color a folder:** right-click it and choose blue, teal, violet or rose.
- **Open Harvest:** click the project name. It brings up the Harvest window, or starts Harvest if it isn't open.
- **Everything else:** right-click empty space for dividers, monitor, Harvest, calendar, startup and exit.
- **Width:** drag the bar's right edge (the pointer changes to a resize arrow).

Settings are in `%APPDATA%\LauncherBar\settings.json`; problems are logged beside it in `error.log`.
The Harvest token and calendar link are encrypted for the Windows user who entered them.

The first time a new version runs, it copies the settings to `%APPDATA%\LauncherBar\backups`. To go back,
exit the bar, copy the backup over `settings.json`, and start the bar again.

## Build

Needs the .NET 10 SDK.

    dotnet test Tests
    dotnet publish App -c Release -o out

`Core` holds the logic that can be tested anywhere. `App` holds the Windows interface.

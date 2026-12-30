# Launcher bar

A slim bar on the left edge of a Windows 11 screen: folders and files you open often, plus
new downloads, the next meeting, a Harvest timer and recent copies.

## Use

Put `LauncherBar.exe` somewhere permanent (for example `Documents\LauncherBar`) and run it.

- **Add:** drag folders or files between rows, or into empty space. **Reorder:** drag a row.
- **Remove:** right-click an item. The real file or folder isn't touched.
- **Color a folder:** right-click it and choose blue, teal, violet or rose.
- **Everything else:** right-click empty space for dividers, monitor, Harvest, calendar, startup and exit.
- **Width:** drag the bar's right edge (the pointer changes to a resize arrow).

Settings are in `%APPDATA%\LauncherBar\settings.json`; problems are logged beside it in `error.log`.
The Harvest token and calendar link are encrypted for the Windows user who entered them.

## Build

Needs the .NET 10 SDK.

    dotnet test Tests
    dotnet publish App -c Release -o out

`Core` holds the logic that can be tested anywhere. `App` holds the Windows interface.

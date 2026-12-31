# Edgebar

A slim bar on the left edge of a Windows 11 screen: folders and files you open often, plus
new downloads, the next meeting, a Harvest timer and the clipboard.

## Use

Put `Edgebar.exe` somewhere permanent (for example `Documents\Edgebar`) and run it.

- **Add:** drag folders or files between rows, or into empty space. **Reorder:** drag a row.
- **Remove:** right-click an item. The real file or folder isn't touched.
- **Color a folder:** right-click it and choose blue, teal, violet or rose.
- **Open Harvest:** click the project name. It brings up the Harvest window, or starts Harvest if it isn't open.
- **Everything else:** right-click empty space for dividers, monitor, Harvest, calendar, startup and exit.
- **Width:** drag the bar's right edge (the pointer changes to a resize arrow).

## Settings and backups

You never need to do anything here in normal use. Updating the app keeps your list, folder colors, bar width and connections.

Edgebar keeps its settings in one file, `settings.json`. To see it, press **Windows+R**, type `%APPDATA%\Edgebar`
and press Enter. That folder holds:

- `settings.json`: your current settings. The Harvest token and calendar link in it are encrypted, and only work for
  the Windows user who entered them, on the same PC.
- `backups`: older copies of `settings.json`. Edgebar adds one each time you start a new version for the first time,
  before it changes anything. The name says when and why, for example `settings 2026-12-30 171500 before 1.7.0.json`.
- `error.log`: problems the app ran into, if there were any.

### If your settings are lost or wrong after an update

1. Right-click empty space on the bar and choose **Exit**.
2. Press **Windows+R**, type `%APPDATA%\Edgebar` and press Enter.
3. Rename `settings.json` to `settings-bad.json`, so you still have it.
4. Open the `backups` folder and copy the backup you want, usually the newest one.
5. Go back to the `Edgebar` folder, paste the copy there, and rename it to `settings.json`.
6. Start `Edgebar.exe`. Your old settings are back.

Windows may hide the `.json` ending. If it does, leave it out of the names you type.

### Coming from Launcher Bar

Up to version 1.6 this app was called Launcher Bar. The first time Edgebar starts, it copies your settings and backups from
the old folder, `%APPDATA%\LauncherBar`, and replaces the old Start with Windows entry. It doesn't change the old folder.

## Build

Needs the .NET 10 SDK.

    dotnet test Tests
    dotnet publish App -c Release -o out

`Core` holds the logic that can be tested anywhere. `App` holds the Windows interface.

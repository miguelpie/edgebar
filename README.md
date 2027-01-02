# Edgebar

A slim bar on the left or right edge of a Windows 11 screen: folders and files you open often, plus
new downloads, the next meeting, a Harvest timer and the clipboard.

**[Download the latest Edgebar](https://github.com/miguelpie/edgebar/releases/latest/download/Edgebar.zip)** (Windows 11, 64-bit)

## Use

Extract the zip, put `Edgebar.exe` somewhere permanent (for example `Documents\Edgebar`) and run it. The app isn't
signed, so if Windows shows a warning, choose **More info**, then **Run anyway**.

- **Add:** drag folders or files between rows, or into empty space. This PC works too: drag it from the left side of File Explorer. **Reorder:** drag a row.
- **Remove:** right-click an item. The real file or folder isn't touched.
- **Color a folder:** right-click it and choose blue, teal, violet, rose, green or gray.
- **Open Harvest:** click the project name. It brings up the Harvest window, or starts Harvest if it isn't open.
- **Everything else:** right-click empty space for dividers, monitor, side of the screen, Harvest, calendar, exporting and importing settings, startup and exit.
- **Width:** drag the bar's inner edge, the one facing the rest of the screen (the pointer changes to a resize arrow). On a thin bar, the Harvest button shows only its icon.

## Settings and backups

Settings are kept in `%APPDATA%\Edgebar\settings.json`, and each update saves a copy in the `backups` folder beside it.
Your Harvest token and calendar link are encrypted and only work for your Windows user on that PC.

To use the same setup on another PC, choose **Export settings** from the right-click menu, and **Import settings** on the other PC.
The file holds your list, colors, width and side. Harvest and the calendar are connected separately on each PC.

To restore a backup, choose **Import settings** and pick a file from the `backups` folder.

## Build

Needs the .NET 10 SDK.

    dotnet test Tests
    dotnet publish App -c Release -o out

`Core` holds the logic that can be tested anywhere. `App` holds the Windows interface.

## License

MIT. See [LICENSE](LICENSE).

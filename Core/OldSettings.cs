namespace Edgebar.Core;

/// <summary>Edgebar was called Launcher Bar up to version 1.6, and kept its settings in a folder of that name.</summary>
public static class OldSettings
{
    /// <summary>Copies the old folder's settings and backups, unless the new folder already has settings. The old folder is left as it was.</summary>
    public static bool Bring(string oldFolder, string newFolder)
    {
        var from = Path.Combine(oldFolder, "settings.json");
        var to = Path.Combine(newFolder, "settings.json");
        if (File.Exists(to) || !File.Exists(from)) return false;

        var backups = Path.Combine(oldFolder, "backups");
        if (Directory.Exists(backups))
        {
            var target = Directory.CreateDirectory(Path.Combine(newFolder, "backups")).FullName;
            foreach (var file in Directory.GetFiles(backups)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
        }
        // Last and in one step, so an interrupted copy starts over next time.
        File.Copy(from, to + ".new", true);
        File.Move(to + ".new", to);
        return true;
    }
}

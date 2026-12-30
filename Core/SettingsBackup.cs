namespace LauncherBar.Core;

public static class SettingsBackup
{
    /// <summary>Copies the settings file aside when a different version of the app wrote it. True means the copy was made.</summary>
    public static bool Copy(string file, string? savedBy, string version, DateTime now)
    {
        if (savedBy == version || !File.Exists(file)) return false;
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(file)!, "backups")).FullName;
        File.Copy(file, Path.Combine(folder, $"settings {now:yyyy-MM-dd HHmmss} before {version}.json"), true);
        return true;
    }
}

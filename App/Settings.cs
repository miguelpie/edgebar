using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Edgebar.Core;
using Microsoft.Win32;

namespace Edgebar;

public sealed class Settings
{
    /// <summary>The app version that last wrote this file. Missing before 1.3.</summary>
    public string? AppVersion { get; set; }
    public List<LauncherItem> Items { get; set; } = [];
    public double Width { get; set; } = 200;
    public string? Monitor { get; set; }
    public BarSide Side { get; set; }
    public bool StartWithWindows { get; set; } = true;
    public long HarvestAccount { get; set; }
    /// <summary>Encrypted for this Windows user, so copying the file to another PC doesn't carry them over.</summary>
    public string? HarvestTokenProtected { get; set; }
    public string? CalendarLinkProtected { get; set; }
    /// <summary>The command Chrome gave for reopening the Harvest window, learned the last time it was open.</summary>
    public string? HarvestCommand { get; set; }

    [JsonIgnore] public string? HarvestToken { get => Unprotect(HarvestTokenProtected); set => HarvestTokenProtected = Protect(value); }
    [JsonIgnore] public string? CalendarLink { get => Unprotect(CalendarLinkProtected); set => CalendarLinkProtected = Protect(value); }

    public static string Folder { get; } = Directory.CreateDirectory(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Edgebar")).FullName;

    public static void BringOld() => OldSettings.Bring(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LauncherBar"), Folder);

    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private static string Version { get; } = typeof(Settings).Assembly.GetName().Version!.ToString(3);

    public static Settings Load()
    {
        var settings = Read();
        try
        {
            if (SettingsBackup.Copy(FilePath, settings.AppVersion, Version, DateTime.Now))
            {
                settings.AppVersion = Version;
                settings.Save();
            }
            else settings.AppVersion = Version;
        }
        // Left unmarked, so the next start tries the backup again.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Log(ex); }
        return settings;
    }

    /// <summary>Copies the saved settings aside before something replaces them. Throws if it can't.</summary>
    public void BackUp(string before) => SettingsBackup.Copy(FilePath, null, before, DateTime.Now);

    private static Settings Read()
    {
        if (!File.Exists(FilePath)) return new();
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new(); }
        catch (JsonException ex)
        {
            // Keep the damaged file so the list can be recovered by hand.
            App.Log(ex);
            File.Copy(FilePath, FilePath + ".damaged", true);
            return new();
        }
    }

    public void Save()
    {
        try
        {
            var temp = FilePath + ".new";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
            File.Move(temp, FilePath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Log(ex); }
    }

    public void ApplyStartup()
    {
        using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        run.DeleteValue("LauncherBar", false); // The name used up to version 1.6
        if (StartWithWindows) run.SetValue("Edgebar", $"\"{Environment.ProcessPath}\"");
        else run.DeleteValue("Edgebar", false);
    }

    private static string? Protect(string? s) => string.IsNullOrEmpty(s) ? null
        : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser));

    private static string? Unprotect(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }
}

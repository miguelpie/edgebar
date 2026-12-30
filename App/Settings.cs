using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LauncherBar.Core;
using Microsoft.Win32;

namespace LauncherBar;

public sealed class Settings
{
    public List<LauncherItem> Items { get; set; } = [];
    public double Width { get; set; } = 200;
    public string? Monitor { get; set; }
    public bool StartWithWindows { get; set; } = true;
    public long HarvestAccount { get; set; }
    /// <summary>Encrypted for this Windows user, so copying the file to another PC doesn't carry them over.</summary>
    public string? HarvestTokenProtected { get; set; }
    public string? CalendarLinkProtected { get; set; }

    [JsonIgnore] public string? HarvestToken { get => Unprotect(HarvestTokenProtected); set => HarvestTokenProtected = Protect(value); }
    [JsonIgnore] public string? CalendarLink { get => Unprotect(CalendarLinkProtected); set => CalendarLinkProtected = Protect(value); }

    public static string Folder { get; } = Directory.CreateDirectory(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LauncherBar")).FullName;

    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static Settings Load()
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
        if (StartWithWindows) run.SetValue("LauncherBar", $"\"{Environment.ProcessPath}\"");
        else run.DeleteValue("LauncherBar", false);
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

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Edgebar.Core;

public enum BarSide { Left, Right }

/// <summary>
/// The part of the settings that makes sense on any PC, for Export and Import. Connections, the monitor and
/// startup stay out. Backups of the settings file use the same names, so they can be imported too.
/// </summary>
public sealed class SetupFile
{
    public List<LauncherItem>? Items { get; set; }
    public double? Width { get; set; }
    public BarSide? Side { get; set; }

    private const string Home = "%USERPROFILE%";
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() }
    };

    /// <param name="home">This Windows user's folder, which may have another name on the next PC.</param>
    public static string Write(IEnumerable<LauncherItem> items, double width, BarSide side, string home)
    {
        home = home.TrimEnd('\\');
        return JsonSerializer.Serialize(new SetupFile
        {
            Width = width, Side = side,
            Items = [.. items.Select(i => With(i, InHome(i.Path, home) ? Home + i.Path[home.Length..] : i.Path))]
        }, Json);
    }

    /// <returns>Null if the text isn't an Edgebar settings file.</returns>
    public static SetupFile? Read(string text, string home)
    {
        SetupFile? file;
        try { file = JsonSerializer.Deserialize<SetupFile>(text, Json); }
        catch (JsonException) { return null; }
        if (file?.Items is null || file.Items.Any(i => i is null || i.Path is null || (i.Kind != ItemKind.Divider && i.Path.Length == 0))) return null;
        file.Items = [.. file.Items.Select(i => With(i, InHome(i.Path, Home) ? home.TrimEnd('\\') + i.Path[Home.Length..] : i.Path))];
        return file;
    }

    private static bool InHome(string path, string home) => home.Length > 0 && path.StartsWith(home, StringComparison.OrdinalIgnoreCase)
        && (path.Length == home.Length || path[home.Length] == '\\');

    private static LauncherItem With(LauncherItem i, string path) => new() { Kind = i.Kind, Path = path, Name = i.Name, Color = i.Color };
}

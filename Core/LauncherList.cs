using System.Text.Json.Serialization;

namespace Edgebar.Core;

public enum ItemKind { Folder, File, Divider }

public enum FolderColor { Blue, Teal, Violet, Rose, Green, Gray }

public sealed class LauncherItem
{
    public ItemKind Kind { get; set; }
    public string Path { get; set; } = "";
    /// <summary>What Windows calls a place such as This PC, whose path isn't readable. Files and folders have none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Name { get; set; }
    /// <summary>Only used for folders.</summary>
    public FolderColor Color { get; set; }

    [JsonIgnore] public string Title => string.IsNullOrEmpty(Name) ? LauncherList.DisplayName(Path) : Name;

    /// <summary>True for a place with no file path, which Windows names by an ID instead.</summary>
    public static bool IsPlace(string path) => path.StartsWith("::{", StringComparison.Ordinal);
}

/// <summary>Rules for the list: naming, inserting and moving.</summary>
public static class LauncherList
{
    public static string DisplayName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var cut = trimmed.LastIndexOfAny(['\\', '/']);
        var name = cut < 0 ? trimmed : trimmed[(cut + 1)..];
        return name.EndsWith(':') || name.Length == 0 ? path : name;
    }

    /// <summary>Adds items at an index, in order. One that's already listed moves there instead of appearing twice.</summary>
    public static void Insert(List<LauncherItem> list, int index, IEnumerable<LauncherItem> added)
    {
        index = Math.Clamp(index, 0, list.Count);
        foreach (var a in added)
        {
            var item = a;
            var old = list.FindIndex(i => i.Kind != ItemKind.Divider && string.Equals(i.Path, item.Path, StringComparison.OrdinalIgnoreCase));
            if (old >= 0)
            {
                item = list[old]; // Keep its color
                list.RemoveAt(old);
                if (old < index) index--;
            }
            list.Insert(index++, item);
        }
    }

    public static void Move(List<LauncherItem> list, LauncherItem item, int index)
    {
        var old = list.IndexOf(item);
        if (old < 0) return;
        list.RemoveAt(old);
        list.Insert(Math.Clamp(old < index ? index - 1 : index, 0, list.Count), item);
    }

    /// <summary>
    /// Where a drop at <paramref name="y"/> lands. Returns the gap index, or -1 when the pointer is
    /// on the middle of a row, which is refused.
    /// </summary>
    public static int DropIndex(IReadOnlyList<(double Top, double Height, bool Divider)> rows, double y, bool allowMiddle)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var (top, height, divider) = rows[i];
            if (y >= top + height) continue;
            var part = (y - top) / height;
            if (allowMiddle || divider) return part < 0.5 ? i : i + 1;
            return part < 0.3 ? i : part > 0.7 ? i + 1 : -1;
        }
        return rows.Count;
    }

    private static readonly string[] Unfinished = [".crdownload", ".part", ".partial", ".tmp", ".download", ".opdownload"];

    public static bool IsFinishedDownload(string name) =>
        !name.StartsWith('.') && !name.StartsWith("~$") && !name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
        && !Unfinished.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase));
}

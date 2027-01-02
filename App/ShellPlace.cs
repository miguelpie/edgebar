using System.Runtime.InteropServices;
using System.Windows;
using Edgebar.Core;

namespace Edgebar;

/// <summary>Places Explorer shows that aren't folders on a drive, such as This PC, Network and the Recycle Bin.</summary>
internal static class ShellPlace
{
    public static List<LauncherItem> From(IDataObject data)
    {
        var items = new List<LauncherItem>();
        if (data.GetData(ShellIdList.Format) is not MemoryStream stream) return items;
        foreach (var id in ShellIdList.Read(stream.ToArray()))
        {
            var path = Name(id, 0x80028000); // The full name that Windows can open again
            if (path is null || !LauncherItem.IsPlace(path)) continue;
            items.Add(new() { Kind = ItemKind.Folder, Path = path, Name = Name(id, 0) });
        }
        return items;
    }

    private static string? Name(byte[] id, uint kind)
    {
        if (SHGetNameFromIDList(id, kind, out var name) != 0) return null;
        try { return Marshal.PtrToStringUni(name); } finally { Marshal.FreeCoTaskMem(name); }
    }

    [DllImport("shell32")] private static extern int SHGetNameFromIDList(byte[] id, uint kind, out IntPtr name);
}

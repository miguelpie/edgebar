using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using LauncherBar.Core;

namespace LauncherBar;

/// <summary>Finds the Harvest window, normally a standalone Chrome app window, and brings it to the front.</summary>
internal static class HarvestWindow
{
    /// <summary>The best match, and the command that would reopen it if it's an app window.</summary>
    public static (IntPtr Window, string? Command)? Find()
    {
        (IntPtr Window, string? Command)? best = null;
        var bestScore = 0;
        // Windows lists the most recently used window first, so that one wins a tie. Minimized windows are included.
        EnumWindows((w, _) =>
        {
            if (!IsWindowVisible(w) || !Read(GetClassName, w).StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal)) return true;
            var title = Read(GetWindowText, w);
            if (title.Length == 0) return true;
            var (id, command, name) = AppDetails(w);
            var score = HarvestWindowRules.Score(new BrowserWindow(title, id, command, name));
            if (score > bestScore) (best, bestScore) = ((w, HarvestWindowRules.IsAppCommand(command) ? command : null), score);
            return true;
        }, IntPtr.Zero);
        return best;
    }

    public static bool Start(string? command)
    {
        if (HarvestWindowRules.SplitCommand(command) is not { } c || !File.Exists(c.Program)) return false;
        Process.Start(new ProcessStartInfo(c.Program, c.Arguments) { UseShellExecute = false })?.Dispose();
        return true;
    }

    private static (string Id, string Command, string Name) AppDetails(IntPtr w)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(w, ref iid, out var store) != 0 || store is null) return ("", "", "");
        try { return (Text(store, 5), Text(store, 2), Text(store, 4)); }
        finally { Marshal.ReleaseComObject(store); }
    }

    private static string Text(IPropertyStore store, uint id)
    {
        var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = id };
        if (store.GetValue(ref key, out var value) != 0) return "";
        try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "" : ""; } // 31 is a Unicode string
        finally { PropVariantClear(ref value); }
    }

    private static string Read(Func<IntPtr, StringBuilder, int, int> get, IntPtr w)
    {
        var text = new StringBuilder(512);
        get(w, text, text.Capacity);
        return text.ToString();
    }

    private delegate bool WindowProc(IntPtr w, IntPtr data);
    [DllImport("user32")] private static extern bool EnumWindows(WindowProc proc, IntPtr data);
    [DllImport("user32")] private static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr w, StringBuilder text, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr w, StringBuilder text, int size);
    [DllImport("shell32")] private static extern int SHGetPropertyStoreForWindow(IntPtr w, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);
    [DllImport("ole32")] private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] private struct PropVariant { public ushort Type, R1, R2, R3; public IntPtr Pointer, Extra; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }
}

using System.Runtime.InteropServices;

namespace LauncherBar;

[StructLayout(LayoutKind.Sequential)]
public struct Rect { public int Left, Top, Right, Bottom; public readonly int Width => Right - Left; public readonly int Height => Bottom - Top; }

public sealed record Display(string Id, string Name, bool Main, Rect Bounds, IntPtr Handle);

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct AppBarData { public int Size; public IntPtr Window; public uint Callback, Edge; public Rect Rect; public IntPtr Param; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size; public Rect Monitor, Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    private delegate bool MonitorProc(IntPtr monitor, IntPtr dc, ref Rect rect, IntPtr data);
    public delegate bool WindowProc(IntPtr window, IntPtr data);

    [DllImport("shell32")] public static extern IntPtr SHAppBarMessage(uint message, ref AppBarData data);
    [DllImport("shell32")] private static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] public static extern int GetWindowLong(IntPtr w, int index);
    [DllImport("user32")] public static extern int SetWindowLong(IntPtr w, int index, int value);
    [DllImport("user32")] public static extern bool AddClipboardFormatListener(IntPtr w);
    [DllImport("user32")] public static extern bool RemoveClipboardFormatListener(IntPtr w);
    [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr w, uint flags);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr w, int command);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr w);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32")] public static extern IntPtr SendMessageTimeout(IntPtr w, uint msg, IntPtr wp, IntPtr lp, uint flags, uint ms, out IntPtr result);
    [DllImport("user32")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr m, ref MonitorInfo info);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice dd, uint flags);
    [DllImport("shcore")] private static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);

    public static double Scale(IntPtr monitor) => GetDpiForMonitor(monitor, 0, out var x, out _) == 0 && x > 0 ? x / 96.0 : 1;

    public static List<Display> Displays()
    {
        var list = new List<Display>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr _, ref Rect _, IntPtr _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(m, ref info)) return true;
            // The interface ID belongs to the physical screen, so it survives docking and reordering.
            var dd = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            var known = EnumDisplayDevices(info.Device, 0, ref dd, 1) && dd.Id.Length > 0;
            list.Add(new(known ? dd.Id : info.Device, info.Device.Replace(@"\\.\DISPLAY", "Display "), (info.Flags & 1) != 0, info.Monitor, m));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static string Downloads()
    {
        if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0)
            try { return Marshal.PtrToStringUni(p)!; } finally { Marshal.FreeCoTaskMem(p); }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
}

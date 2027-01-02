using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Edgebar.Core;

namespace Edgebar;

/// <summary>Opens files and folders, switching to a folder's Explorer window when it's already open.</summary>
internal static class Opener
{
    /// <returns>A message for the user if it couldn't be opened, otherwise null.</returns>
    public static Task<string?> Open(LauncherItem item)
    {
        // Explorer's objects need an STA thread, and an offline drive can take many seconds to
        // answer, so none of this runs on the bar's own thread.
        var done = new TaskCompletionSource<string?>();
        var thread = new Thread(() =>
        {
            try { done.SetResult(OpenNow(item)); }
            catch (Exception ex) { App.Log(ex); done.SetResult($"Couldn’t open “{item.Title}”. {ex.Message}"); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static string? OpenNow(LauncherItem item)
    {
        var name = item.Title;
        if (item.Kind == ItemKind.Folder)
        {
            if (SwitchTo(item.Path)) return null;
            var place = LauncherItem.IsPlace(item.Path);
            if (!place && !Directory.Exists(item.Path)) return Missing(item.Path, name);
            Process.Start("explorer.exe", $"\"{(place ? "shell:" : "")}{item.Path}\"")?.Dispose();
            return null;
        }
        if (!File.Exists(item.Path)) return Missing(item.Path, name);
        try
        {
            Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(item.Path) ?? "" })?.Dispose();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { } // The user said no to a Windows prompt.
        return null;
    }

    private static string Missing(string path, string name)
    {
        var root = Path.GetPathRoot(path);
        return !string.IsNullOrEmpty(root) && Directory.Exists(root)
            ? $"Can’t find “{name}”. It may have been moved, renamed or deleted."
            : $"Can’t reach “{name}”. Check your network connection or drive, then try again.";
    }

    private static bool SwitchTo(string path)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is null) return false;
            dynamic shell = Activator.CreateInstance(type)!;
            dynamic windows = shell.Windows();
            var matches = new List<(IntPtr Window, IntPtr Tab)>();
            for (var i = 0; i < (int)windows.Count; i++)
            {
                try
                {
                    dynamic? w = windows.Item(i);
                    if (w is null || !Same((string)w.Document.Folder.Self.Path, path)) continue;
                    matches.Add(((IntPtr)(long)w.HWND, TabOf(w)));
                }
                catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException) { }
            }
            // Prefer a window already showing the folder over one with it in a background tab.
            foreach (var (window, tab) in matches)
                if (tab == IntPtr.Zero || ActiveTab(window) == tab) return Raise(window);
            foreach (var (window, tab) in matches)
                if (SelectTab(window, tab)) return Raise(window);
        }
        // This is only a convenience, so any failure falls through to opening the folder normally.
        catch (Exception ex) { App.Log(ex); }
        return false;
    }

    private static bool Same(string a, string b) =>
        string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    internal static bool Raise(IntPtr window)
    {
        if (Native.IsIconic(window)) Native.ShowWindow(window, 9);
        Native.SetForegroundWindow(window);
        return true;
    }

    private static IntPtr ActiveTab(IntPtr window) => Native.FindWindowEx(window, IntPtr.Zero, "ShellTabWindowClass", null);

    /// <summary>
    /// Windows has no supported way to pick a tab. This sends Explorer the command its own keyboard
    /// shortcuts use and checks the result. If it ever stops working, a new window opens instead.
    /// </summary>
    private static bool SelectTab(IntPtr window, IntPtr tab)
    {
        const uint command = 0x0111, abortIfHung = 2;
        var original = ActiveTab(window);
        var count = 0;
        for (var t = original; t != IntPtr.Zero; t = Native.FindWindowEx(window, t, "ShellTabWindowClass", null)) count++;
        for (var i = 1; i <= count; i++)
        {
            Native.SendMessageTimeout(ActiveTab(window), command, 0xA221, i, abortIfHung, 300, out _);
            Thread.Sleep(40);
            if (ActiveTab(window) == tab) return true;
        }
        return false;
    }

    private static IntPtr TabOf(object window)
    {
        try
        {
            var service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"); // Top-level browser
            var browser = typeof(IShellBrowser).GUID;
            if (window is IServiceProvider p && p.QueryService(ref service, ref browser, out var o) == 0 && o is IShellBrowser b)
                return b.GetWindow(out var handle) == 0 ? handle : IntPtr.Zero;
        }
        catch (COMException) { }
        return IntPtr.Zero;
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? result);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig] int GetWindow(out IntPtr handle);
    }
}

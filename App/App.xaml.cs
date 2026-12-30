using System.Windows;

namespace LauncherBar;

public partial class App : Application
{
    private Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _single = new Mutex(true, "LauncherBar.SingleInstance", out var first);
        if (!first) { Shutdown(); return; }

        DispatcherUnhandledException += (_, a) => { Log(a.Exception); a.Handled = MainWindow is { IsLoaded: true }; };
        TaskScheduler.UnobservedTaskException += (_, a) => { Log(a.Exception); a.SetObserved(); };

        MainWindow = new BarWindow(Settings.Load());
        MainWindow.Show();
    }

    public static void Log(Exception ex)
    {
        try { File.AppendAllText(Path.Combine(Settings.Folder, "error.log"), $"{DateTime.Now:s} {ex}\n\n"); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}

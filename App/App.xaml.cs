using System.Windows;

namespace Edgebar;

public partial class App : Application
{
    private Mutex? _single, _old;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _single = new Mutex(true, "Edgebar.SingleInstance", out var first);
        if (!first) { Shutdown(); return; }
        // Versions up to 1.6 ran under the old name. Holding their lock also keeps an old copy from starting beside this one.
        _old = new Mutex(true, "LauncherBar.SingleInstance", out var alone);
        if (!alone) { Stop("Launcher Bar, the old version of Edgebar, is still running.\n\nRight-click empty space on it and choose Exit, then start Edgebar again."); return; }

        DispatcherUnhandledException += (_, a) => { Log(a.Exception); a.Handled = MainWindow is { IsLoaded: true }; };
        TaskScheduler.UnobservedTaskException += (_, a) => { Log(a.Exception); a.SetObserved(); };

        // Starting without the old settings would look like they were lost, so don't.
        try { Settings.BringOld(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log(ex);
            Stop("Edgebar couldn’t copy your settings from Launcher Bar. Nothing was changed. Try starting Edgebar again.\n\n" + ex.Message);
            return;
        }

        MainWindow = new BarWindow(Settings.Load());
        MainWindow.Show();
    }

    private void Stop(string message)
    {
        MessageBox.Show(message, "Edgebar");
        Shutdown();
    }

    public static void Log(Exception ex)
    {
        try { File.AppendAllText(Path.Combine(Settings.Folder, "error.log"), $"{DateTime.Now:s} {ex}\n\n"); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}

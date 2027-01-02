using System.Windows;
using Edgebar.Core;
using Microsoft.Win32;

namespace Edgebar;

/// <summary>Export and Import, for using the same setup on another PC.</summary>
public partial class BarWindow
{
    private const string SetupFilter = "Edgebar settings (*.json)|*.json";
    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private void ExportSettings()
    {
        var dialog = new SaveFileDialog { Title = "Export settings", FileName = "Edgebar settings.json", Filter = SetupFilter, DefaultExt = ".json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, SetupFile.Write(_settings.Items, _settings.Width, _settings.Side, Home));
            Tell($"Settings exported to “{Path.GetFileName(dialog.FileName)}”.", Scroller);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Log(ex); Tell("Couldn’t save the file. " + ex.Message, Scroller); }
    }

    private void ImportSettings()
    {
        var dialog = new OpenFileDialog { Title = "Import settings", Filter = SetupFilter };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (SetupFile.Read(File.ReadAllText(dialog.FileName), Home) is not { Items: { } items } file)
            {
                Tell("That isn’t an Edgebar settings file. Nothing was changed.", Scroller);
                return;
            }
            if (_settings.Items.Count > 0 && MessageBox.Show(this,
                "Replace this PC’s list, colors, width and side with the ones in the file?\n\nYour current settings are backed up first. Harvest and calendar stay connected.",
                "Import settings", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            _settings.BackUp("import");
            _settings.Items = items;
            if (file.Width is { } width) _settings.Width = Math.Clamp(width, MinBar, MaxBar);
            _settings.Save();
            MoveTo(file.Side ?? _settings.Side);
            Place();
            DrawRows();
            Tell("Settings imported.", Scroller);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Log(ex); Tell("Couldn’t import. Nothing was changed. " + ex.Message, Scroller); }
    }
}

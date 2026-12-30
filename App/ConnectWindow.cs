using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LauncherBar;

/// <summary>Asks for one secret, checks that it works, and only then closes.</summary>
internal sealed class ConnectWindow : Window
{
    public bool Disconnected { get; private set; }

    public ConnectWindow(string title, string steps, string linkText, string link, bool connected, Func<string, Task<string?>> check)
    {
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        Topmost = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;

        var box = new PasswordBox { Height = 32, Padding = new Thickness(6, 0, 6, 0), VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xA4, 0x26, 0x2C)), Margin = new Thickness(0, 8, 0, 0) };
        var open = new Button { Content = linkText, Padding = new Thickness(12, 5, 12, 5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 12) };
        open.Click += (_, _) => BarWindow.OpenWeb(link);

        var connect = new Button { Content = "Connect", IsDefault = true, MinWidth = 90, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0) };
        connect.Click += async (_, _) =>
        {
            var value = box.Password.Trim();
            if (value.Length == 0) { problem.Text = "Paste it in the box first."; return; }
            connect.IsEnabled = false;
            problem.Text = "";
            connect.Content = "Checking…";
            var result = await check(value);
            if (!IsLoaded) return;
            connect.IsEnabled = true;
            connect.Content = "Connect";
            if (result is null) DialogResult = true; else problem.Text = result;
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        if (connected)
        {
            var off = new Button { Content = "Disconnect", MinWidth = 90, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
            off.Click += (_, _) => { Disconnected = true; DialogResult = true; };
            buttons.Children.Add(off);
        }
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Padding = new Thickness(12, 5, 12, 5) });
        buttons.Children.Add(connect);

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { new TextBlock { Text = steps, TextWrapping = TextWrapping.Wrap, LineHeight = 20 }, open, box, problem, buttons }
        };
        Loaded += (_, _) => box.Focus();
    }
}

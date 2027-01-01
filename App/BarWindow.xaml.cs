using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Edgebar.Core;

namespace Edgebar;

/// <summary>The bar: its place on screen and its list. The tools below the list are in BarWindow.Tools.cs.</summary>
public partial class BarWindow : Window
{
    private const string RowFormat = "Edgebar.Row";
    private const uint Callback = 0x8001; // WM_APP + 1
    private const double MinBar = 120, MaxBar = 480;

    private readonly Settings _settings;
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    private IntPtr _handle;
    private uint _taskbarCreated;
    private bool _docked, _placing;
    private IntPtr _screen;
    private Rect _place; // Where the bar is, in physical pixels
    private Point _pressed;
    private FrameworkElement? _pressedRow;

    public BarWindow(Settings settings)
    {
        _settings = settings;
        InitializeComponent();
        _settle.Tick += (_, _) => { _settle.Stop(); Place(); };
        _noticeTimer.Tick += (_, _) => { _noticeTimer.Stop(); Notice.IsOpen = false; };
        PreviewMouseDown += (_, _) => Notice.IsOpen = false;
        MouseRightButtonUp += (_, e) =>
        {
            if (HasOwnMenu(e.OriginalSource as DependencyObject)) return;
            e.Handled = true;
            BarMenu().IsOpen = true;
        };
        ArrangeForSide();
        DrawRows();
    }

    private Brush Paint(string key) => (Brush)FindResource(key);

    // ---- Place on screen ----

    private bool OnRight => _settings.Side == BarSide.Right;

    /// <summary>The side facing the rest of the screen, where tooltips and notices go.</summary>
    private PlacementMode Inward => OnRight ? PlacementMode.Left : PlacementMode.Right;

    private void ArrangeForSide()
    {
        var edge = new GridLength(5);
        var rest = new GridLength(1, GridUnitType.Star);
        (LeftColumn.Width, RightColumn.Width) = OnRight ? (edge, rest) : (rest, edge);
        Grid.SetColumn(Edge, OnRight ? 0 : 1);
        Grid.SetColumn(Body, OnRight ? 1 : 0);
        Body.Margin = OnRight ? new Thickness(2, 8, 7, 8) : new Thickness(7, 8, 2, 8);
        Notice.Placement = Inward;
        Notice.HorizontalOffset = OnRight ? -6 : 6;
        ToolTipService.SetPlacement(MeetingBox, Inward);
        ToolTipService.SetPlacement(TimerOpen, Inward);
    }

    private void MoveTo(BarSide side)
    {
        if (_settings.Side == side) return;
        _settings.Side = side;
        _settings.Save();
        Notice.IsOpen = false;
        ArrangeForSide();
        Place();
        // These are drawn with their tooltips on the inner side.
        DrawRows();
        DrawClips();
        DrawDownloads();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        // A tool window stays out of Alt+Tab.
        Native.SetWindowLong(_handle, -20, Native.GetWindowLong(_handle, -20) | 0x80);
        _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        HwndSource.FromHwnd(_handle)!.AddHook(OnMessage);
        Register();
        StartTools();
        try { _settings.ApplyStartup(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { App.Log(ex); }
    }

    protected override void OnClosed(EventArgs e)
    {
        StopTools();
        if (_docked) Send(1); // Give the space back
        base.OnClosed(e);
    }

    private Native.AppBarData Data() => new()
    {
        Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.AppBarData>(), Window = _handle, Callback = Callback
    };

    private void Send(uint message) { var d = Data(); Native.SHAppBarMessage(message, ref d); }

    private void Register()
    {
        var d = Data();
        _docked = Native.SHAppBarMessage(0, ref d) != IntPtr.Zero;
        Place();
    }

    /// <summary>Reserves the chosen edge of the chosen monitor and moves the bar there. Works in physical pixels.</summary>
    private void Place()
    {
        if (_placing) return;
        var screens = Native.Displays();
        var screen = screens.Find(s => s.Id == _settings.Monitor) ?? screens.Find(s => s.Main) ?? screens.FirstOrDefault();
        if (screen is null) return;
        _placing = true;
        try
        {
            _screen = screen.Handle;
            var width = (int)Math.Round(Math.Clamp(_settings.Width, MinBar, MaxBar) * Native.Scale(screen.Handle));
            var d = Data();
            d.Edge = OnRight ? 2u : 0u;
            d.Rect = screen.Bounds;
            Narrow(ref d.Rect, width);
            if (_docked)
            {
                Native.SHAppBarMessage(2, ref d); // Ask: Windows trims the rectangle to miss the taskbar
                Narrow(ref d.Rect, width);
                Native.SHAppBarMessage(3, ref d); // Reserve
            }
            Native.SetWindowPos(_handle, IntPtr.Zero, d.Rect.Left, d.Rect.Top, d.Rect.Width, d.Rect.Height, 0x0014);
            _place = d.Rect;
        }
        finally { _placing = false; }
    }

    /// <summary>Makes the rectangle as wide as the bar, against the bar's side of the screen.</summary>
    private void Narrow(ref Rect r, int width)
    {
        if (OnRight) r.Left = r.Right - width;
        else r.Right = r.Left + width;
    }

    private void PlaceSoon() { _settle.Stop(); _settle.Start(); }

    private IntPtr OnMessage(IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        switch (msg)
        {
            case (int)Callback when wp == 1: // Another bar or the taskbar moved
                PlaceSoon();
                break;
            case (int)Callback when wp == 2: // A full-screen window opened or closed
                var here = Native.MonitorFromWindow(Native.GetForegroundWindow(), 2) == _screen;
                if (lp == IntPtr.Zero) Topmost = true;
                else if (here) { Topmost = false; Native.SetWindowPos(_handle, 1, 0, 0, 0, 0, 0x0013); }
                break;
            case 0x007E or 0x02E0: // Display or scaling changed
                PlaceSoon();
                break;
            case 0x0006: Send(6); break; // Activated
            case 0x0047 when _docked && !_placing: Send(9); break; // Moved
            case 0x031D: ClipboardChanged(); break;
            case var m when m == (int)_taskbarCreated && m != 0: // Explorer restarted and forgot the bar
                Register();
                break;
        }
        return IntPtr.Zero;
    }

    private void Edge_Delta(object sender, DragDeltaEventArgs e)
    {
        var width = Math.Clamp(ActualWidth + (OnRight ? -e.HorizontalChange : e.HorizontalChange), MinBar, MaxBar);
        // In one step, so the outer side stays put when the bar is on the right.
        Narrow(ref _place, (int)Math.Round(width * Native.Scale(_screen)));
        Native.SetWindowPos(_handle, IntPtr.Zero, _place.Left, _place.Top, _place.Width, _place.Height, 0x0014);
    }

    private void Edge_Done(object sender, DragCompletedEventArgs e)
    {
        _settings.Width = ActualWidth;
        _settings.Save();
        Place();
    }

    // ---- Menus ----

    private static MenuItem Item(string text, Action click)
    {
        var item = new MenuItem { Header = text };
        item.Click += (_, _) => click();
        return item;
    }

    private static bool HasOwnMenu(DependencyObject? at)
    {
        for (; at is Visual; at = VisualTreeHelper.GetParent(at))
            if (at is FrameworkElement { Tag: LauncherItem }) return true;
        return false;
    }

    private ContextMenu BarMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Add divider", () =>
        {
            _settings.Items.Add(new LauncherItem { Kind = ItemKind.Divider });
            ListChanged();
            Dispatcher.BeginInvoke(Scroller.ScrollToEnd, DispatcherPriority.Loaded);
        }));
        var monitors = new MenuItem { Header = "Choose monitor" };
        foreach (var s in Native.Displays())
        {
            var item = Item($"{s.Name}{(s.Main ? " (main)" : "")}, {s.Bounds.Width} × {s.Bounds.Height}", () =>
            {
                _settings.Monitor = s.Id;
                _settings.Save();
                Place();
            });
            item.IsChecked = s.Handle == _screen;
            monitors.Items.Add(item);
        }
        menu.Items.Add(monitors);
        var sides = new MenuItem { Header = "Side of the screen" };
        foreach (var side in Enum.GetValues<BarSide>())
        {
            var item = Item(side.ToString(), () => MoveTo(side));
            item.IsChecked = _settings.Side == side;
            sides.Items.Add(item);
        }
        menu.Items.Add(sides);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(_settings.HarvestTokenProtected is null ? "Connect Harvest…" : "Harvest connection…", ConnectHarvest));
        menu.Items.Add(Item(_settings.CalendarLinkProtected is null ? "Connect calendar…" : "Calendar connection…", ConnectCalendar));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Export settings…", ExportSettings));
        menu.Items.Add(Item("Import settings…", ImportSettings));
        menu.Items.Add(new Separator());
        var startup = Item("Start with Windows", () =>
        {
            _settings.StartWithWindows = !_settings.StartWithWindows;
            _settings.Save();
            _settings.ApplyStartup();
        });
        startup.IsChecked = _settings.StartWithWindows;
        menu.Items.Add(startup);
        menu.Items.Add(Item("Exit", Close));
        return menu;
    }

    private void Tell(string message, UIElement target)
    {
        NoticeText.Text = message;
        Notice.IsOpen = false;
        Notice.PlacementTarget = target;
        Notice.IsOpen = true;
        _noticeTimer.Stop();
        _noticeTimer.Start();
    }

    // ---- The list ----

    private void ListChanged() { _settings.Save(); DrawRows(); }

    private void DrawRows()
    {
        Rows.Children.Clear();
        EmptyHint.Visibility = _settings.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var item in _settings.Items) Rows.Children.Add(item.Kind == ItemKind.Divider ? DividerRow(item) : ItemRow(item));
    }

    private FrameworkElement DividerRow(LauncherItem item)
    {
        var row = new Border
        {
            Tag = item, Height = 11, Background = Brushes.Transparent, Cursor = Cursors.SizeNS,
            Child = new Border { Height = 2, Background = Paint("Divider"), Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center },
            ContextMenu = new ContextMenu { Items = { Item("Remove divider", () => Remove(item)) } }
        };
        MakeDraggable(row);
        return row;
    }

    private FrameworkElement ItemRow(LauncherItem item)
    {
        var folder = item.Kind == ItemKind.Folder;
        var row = new Button
        {
            Tag = item, Style = (Style)FindResource("Plain"), Margin = new Thickness(0, 0, 0, 2),
            Background = Paint(folder ? $"Folder{item.Color}" : "File"),
            Content = new TextBlock { Text = item.Title, Foreground = Paint(folder ? "FolderText" : "FileText"), TextTrimming = TextTrimming.CharacterEllipsis },
            ToolTip = LauncherItem.IsPlace(item.Path) ? item.Title : item.Path,
            ContextMenu = new ContextMenu { Items = { Item("Remove from Edgebar", () => Remove(item)) } }
        };
        if (folder) AddColors(row.ContextMenu, item);
        ToolTipService.SetPlacement(row, Inward);
        System.Windows.Automation.AutomationProperties.SetName(row, item.Title);
        row.Click += async (_, _) =>
        {
            row.IsEnabled = false;
            var problem = await Opener.Open(item);
            row.IsEnabled = true;
            if (problem is not null) Tell(problem, row);
        };
        MakeDraggable(row);
        return row;
    }

    private void AddColors(ContextMenu menu, LauncherItem item)
    {
        menu.Items.Add(new Separator());
        foreach (var color in Enum.GetValues<FolderColor>())
        {
            var choice = Item(color.ToString(), () => { item.Color = color; ListChanged(); });
            choice.Icon = new Border
            {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(3), Background = Paint($"Folder{color}"),
                Child = item.Color != color ? null : new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M4,8.2 L7,11 L12,5.2"), Stroke = Brushes.White, StrokeThickness = 1.8
                }
            };
            System.Windows.Automation.AutomationProperties.SetName(choice, item.Color == color ? $"{color}, current color" : $"{color}");
            menu.Items.Add(choice);
        }
    }

    private void Remove(LauncherItem item) { _settings.Items.Remove(item); ListChanged(); }

    private void MakeDraggable(FrameworkElement row)
    {
        row.PreviewMouseLeftButtonDown += (_, e) => { _pressed = e.GetPosition(this); _pressedRow = row; };
        row.PreviewMouseMove += (_, e) =>
        {
            if (_pressedRow != row || e.LeftButton != MouseButtonState.Pressed || !MovedEnough(e)) return;
            _pressedRow = null;
            row.Opacity = 0.5;
            if (row is ButtonBase b) b.ReleaseMouseCapture();
            DragDrop.DoDragDrop(row, new DataObject(RowFormat, row.Tag), DragDropEffects.Move);
            row.Opacity = 1;
            EndDrag();
        };
    }

    private bool MovedEnough(MouseEventArgs e)
    {
        var d = e.GetPosition(this) - _pressed;
        return Math.Abs(d.X) > SystemParameters.MinimumHorizontalDragDistance || Math.Abs(d.Y) > SystemParameters.MinimumVerticalDragDistance;
    }

    private int DropIndex(DragEventArgs e)
    {
        var rows = Rows.Children.Cast<FrameworkElement>()
            .Select(r => (r.TranslatePoint(new Point(), Rows).Y, r.ActualHeight, ((LauncherItem)r.Tag).Kind == ItemKind.Divider)).ToList();
        return LauncherList.DropIndex(rows, e.GetPosition(Rows).Y, e.Data.GetDataPresent(RowFormat));
    }

    private void List_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        var ours = e.Data.GetDataPresent(RowFormat);
        if (!ours && !e.Data.GetDataPresent(DataFormats.FileDrop) && !e.Data.GetDataPresent(ShellIdList.Format)) return;

        var y = e.GetPosition(Scroller).Y;
        if (y < 16) Scroller.LineUp(); else if (y > Scroller.ActualHeight - 16) Scroller.LineDown();

        var index = DropIndex(e);
        if (index < 0)
        {
            DropLine.Visibility = Visibility.Collapsed;
            if (!Notice.IsOpen) Tell("Can’t drop here. Drop between rows to add.", Scroller);
            return;
        }
        Notice.IsOpen = false;
        e.Effects = ours ? DragDropEffects.Move
            : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
        var at = index < Rows.Children.Count ? Rows.Children[index].TranslatePoint(new Point(), Rows).Y : Rows.ActualHeight;
        DropLine.Width = Rows.ActualWidth;
        Canvas.SetTop(DropLine, Math.Max(0, at - 2.5));
        DropLine.Visibility = Visibility.Visible;
    }

    private void List_DragLeave(object sender, DragEventArgs e) => EndDrag();

    private void EndDrag() { DropLine.Visibility = Visibility.Collapsed; Notice.IsOpen = false; }

    private void List_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        EndDrag();
        var index = DropIndex(e);
        if (index < 0) { e.Effects = DragDropEffects.None; return; }
        if (e.Data.GetData(RowFormat) is LauncherItem moved) LauncherList.Move(_settings.Items, moved, index);
        else
        {
            var added = e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths
                ? paths.Select(p => new LauncherItem { Path = p, Kind = Directory.Exists(p) ? ItemKind.Folder : ItemKind.File }).ToList()
                : ShellPlace.From(e.Data);
            if (added.Count == 0)
            {
                e.Effects = DragDropEffects.None;
                Tell("That can’t be added to Edgebar.", Scroller);
                return;
            }
            // Never report a move: Explorer would delete the original.
            e.Effects = e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
            LauncherList.Insert(_settings.Items, index, added);
        }
        ListChanged();
    }
}

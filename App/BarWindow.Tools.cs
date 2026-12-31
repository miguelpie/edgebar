using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Edgebar.Core;

namespace Edgebar;

public partial class BarWindow
{
    private const int MaxClips = 4, MaxDownloads = 5;
    private static readonly TimeSpan DownloadLife = TimeSpan.FromMinutes(10);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _harvestPoll = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _calendarPoll = new() { Interval = TimeSpan.FromMinutes(5) };

    private readonly List<object> _clips = []; // Text or pictures, newest first. Never written to disk.
    private readonly List<(string Path, DateTime Arrived)> _downloads = [];
    private FileSystemWatcher? _watcher;
    private HarvestClient? _harvest;
    private HarvestEntry? _entry;
    private string? _harvestProblem, _calendarProblem;
    private bool _harvestChecking, _harvestChanging, _harvestLoaded, _calendarLoaded;
    private int _harvestTurn; // Goes up when a check in progress becomes out of date
    private DateTime _harvestPausedUntil;
    private List<Meeting> _meetings = [];
    private Meeting? _meeting;

    private void StartTools()
    {
        Native.AddClipboardFormatListener(_handle);
        WatchDownloads();
        _tick.Tick += (_, _) => { DrawTimer(); DrawMeeting(); DrawDownloads(); LearnHarvestWindow(); };
        _harvestPoll.Tick += (_, _) => RefreshHarvest();
        _calendarPoll.Tick += (_, _) => RefreshCalendar();
        Microsoft.Win32.SystemEvents.PowerModeChanged += Woke;
        DrawClips();
        DrawDownloads();
        SetUpHarvest();
        DrawMeeting();
        RefreshCalendar();
        _tick.Start(); _harvestPoll.Start(); _calendarPoll.Start();
    }

    private void StopTools()
    {
        Native.RemoveClipboardFormatListener(_handle);
        Microsoft.Win32.SystemEvents.PowerModeChanged -= Woke;
        _watcher?.Dispose();
    }

    private void Woke(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Resume) Dispatcher.BeginInvoke(() => { RefreshHarvest(); RefreshCalendar(); PlaceSoon(); });
    }

    // ---- Next meeting ----

    private async void RefreshCalendar()
    {
        var link = _settings.CalendarLink;
        if (link is null) { _meetings = []; _calendarProblem = null; DrawMeeting(); return; }
        try
        {
            _meetings = await LoadCalendar(link);
            _calendarProblem = null;
            _calendarLoaded = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { _calendarProblem = "Can’t reach the calendar"; }
        catch (Exception ex) { App.Log(ex); _calendarProblem = "Can’t read the calendar"; }
        DrawMeeting();
    }

    private static Task<List<Meeting>> LoadCalendar(string link) =>
        Task.Run(async () => CalendarFeed.Parse(await Http.GetStringAsync(link), DateTimeOffset.Now));

    private void DrawMeeting()
    {
        var now = DateTimeOffset.Now;
        _meeting = CalendarFeed.Next(_meetings, now, TimeZoneInfo.Local);
        JoinButton.Visibility = _meeting?.JoinUrl is null ? Visibility.Collapsed : Visibility.Visible;
        MeetingBox.ToolTip = _meeting?.Title;
        CalendarState.Text =
            _settings.CalendarLinkProtected is null ? "Right-click to connect"
            : _calendarLoaded ? ""
            : _calendarProblem ?? "Loading…";
        CalendarState.Visibility = CalendarState.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        MeetingBox.Visibility = CalendarState.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var soon = _meeting is { } next && next.Start - now <= TimeSpan.FromMinutes(5);
        MeetingTitle.Text = _meeting?.Title ?? "Nothing else today";
        MeetingTime.Text = _meeting is { } m ? CalendarFeed.Describe(m, now, TimeZoneInfo.Local) : _calendarProblem ?? "";
        MeetingTime.Foreground = Paint(soon ? "Accent" : "BoxQuiet");
        MeetingTime.Visibility = MeetingTime.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Highlight(JoinButton, soon);
        // A meeting's name is cut to one line, but a message shows in full.
        MeetingTitle.TextTrimming = _meeting is null ? TextTrimming.None : TextTrimming.CharacterEllipsis;
        MeetingTitle.TextWrapping = _meeting is null ? TextWrapping.Wrap : TextWrapping.NoWrap;
        FitMeeting();
    }

    // ---- Thin bars ----

    private void Tools_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged) return;
        FitMeeting();
        FitTimer();
    }

    private static readonly Size Unlimited = new(double.PositiveInfinity, double.PositiveInfinity);

    /// <summary>Moves Join under the meeting when there's little room beside it.</summary>
    private void FitMeeting()
    {
        const double roomForText = 84;
        if (Tools.ActualWidth == 0) return;
        var row = (DockPanel)JoinButton.Parent;
        JoinButton.Margin = new Thickness(8, 0, 0, 0);
        JoinButton.Measure(Unlimited);
        // The box is inset by the card's margin and padding, and has its own padding.
        var below = Tools.ActualWidth - 16 - MeetingBox.Padding.Left - MeetingBox.Padding.Right - JoinButton.DesiredSize.Width < roomForText;
        DockPanel.SetDock(JoinButton, below ? Dock.Bottom : Dock.Right);
        if (below) JoinButton.Margin = new Thickness(0, 5, 2, 1);
        MeetingTime.TextWrapping = below ? TextWrapping.Wrap : TextWrapping.NoWrap;
        row.InvalidateMeasure();
    }

    /// <summary>Leaves only the icon on Stop and Start when the word would crowd out the time.</summary>
    private void FitTimer()
    {
        var room = ((FrameworkElement)TimerRow.Parent).ActualWidth;
        if (room == 0) return;
        TimerButton.Content = null;
        TimerButton.Margin = new Thickness(6, 0, 0, 0);
        TimerDot.Margin = new Thickness(0, 1, 7, 0);
        double need = 0;
        foreach (UIElement part in TimerRow.Children) { part.Measure(Unlimited); need += part.DesiredSize.Width; }
        var tight = need > room;
        TimerButton.ToolTip = null;
        if (tight && _entry is { } entry)
        {
            TimerButton.Content = "IconOnly";
            TimerButton.Margin = new Thickness(4, 0, 0, 0);
            TimerDot.Margin = new Thickness(0, 1, 5, 0);
            TimerButton.ToolTip = entry.Running ? "Stop" : "Start";
        }
        TimerRow.InvalidateMeasure();
    }

    private void Join_Click(object sender, RoutedEventArgs e)
    {
        if (_meeting?.JoinUrl is { } url) OpenWeb(url);
    }

    internal static void OpenWeb(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();

    private void ConnectCalendar()
    {
        string? accepted = null;
        var dialog = new ConnectWindow("Connect calendar",
            "In Google Calendar on the web, open Settings, choose your calendar on the left, and copy “Secret address in iCal format”. Paste it here.",
            "Open Google Calendar settings", "https://calendar.google.com/calendar/r/settings", _settings.CalendarLinkProtected is not null,
            async link =>
            {
                if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                    return "That isn’t a full https:// link.";
                try { await LoadCalendar(link); }
                catch (HttpRequestException) { return "Google didn’t return a calendar for that link. Check that you copied the secret address."; }
                catch (TaskCanceledException) { return "The calendar took too long to answer. Try again."; }
                catch (Exception ex) { App.Log(ex); return "That link doesn’t lead to a calendar."; }
                accepted = link;
                return null;
            }) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _settings.CalendarLink = dialog.Disconnected ? null : accepted;
        _settings.Save();
        _calendarLoaded = false;
        RefreshCalendar();
    }

    // ---- Harvest ----

    private void SetUpHarvest()
    {
        _harvest = _settings.HarvestToken is { } t ? new HarvestClient(Http, t, _settings.HarvestAccount) : null;
        _entry = null;
        _harvestProblem = null;
        _harvestLoaded = false;
        _harvestChecking = _harvestChanging = false;
        _harvestPausedUntil = default;
        _harvestTurn++;
        DrawTimer();
        RefreshHarvest();
    }

    private async void RefreshHarvest()
    {
        if (_harvest is not { } client || _harvestChecking || _harvestChanging || DateTime.UtcNow < _harvestPausedUntil) return;
        var turn = _harvestTurn;
        _harvestChecking = true;
        await UseHarvest(turn, () => client.GetCurrent(DateOnly.FromDateTime(DateTime.Now)));
        if (turn != _harvestTurn) return;
        _harvestChecking = false;
        DrawTimer();
    }

    /// <summary>Runs the action, and drops its result if a click or a new connection has overtaken it.</summary>
    private async Task UseHarvest(int turn, Func<Task<HarvestEntry?>> action)
    {
        HarvestEntry? entry = null;
        string? problem = null;
        TimeSpan? pause = null;
        try { entry = await action(); }
        catch (HarvestException ex) { (problem, pause) = (ex.Message, ex.RetryAfter); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { problem = "Can’t reach Harvest"; }
        catch (Exception ex) { App.Log(ex); problem = "Can’t read Harvest’s reply"; }

        if (turn != _harvestTurn) return;
        if (pause is { } wait)
        {
            _harvestPausedUntil = DateTime.UtcNow + wait;
            // A skipped check is no news, so keep showing what's known. A click that failed is.
            if (_harvestLoaded && !_harvestChanging) return;
        }
        _harvestProblem = problem;
        if (problem is not null) return;
        _entry = entry;
        _harvestLoaded = true;
    }

    private void DrawTimer()
    {
        // A string, because the button's style compares it with the text "True".
        TimerButton.Tag = _entry is { Running: true } ? "True" : "False";
        System.Windows.Automation.AutomationProperties.SetName(TimerButton, _entry is { Running: true } ? "Stop timer" : "Start timer");
        TimerButton.IsEnabled = _entry is not null && !_harvestChanging;
        // Same order as Harvest's own list: project (client), then task. Hovering shows names too long to fit.
        var client = _entry is { Client.Length: > 0 } c ? $" ({c.Client})" : "";
        var none = _entry is null && _harvest is not null && _harvestLoaded && _harvestProblem is null;
        (TimerProject.Text, TimerClient.Text, TimerTask.Text) =
            _entry is { } e ? (e.Project, client, e.Task) : ("No timer today", "", "Start one in Harvest");
        TimerOpen.ToolTip = _entry is null ? "Open Harvest" : $"{TimerProject.Text}{client}\n{TimerTask.Text}\nClick to open Harvest";
        System.Windows.Automation.AutomationProperties.SetName(TimerOpen, $"Open Harvest. {TimerProject.Text}{client}, {TimerTask.Text}");
        TimerOpen.Visibility = _entry is not null || none ? Visibility.Visible : Visibility.Collapsed;
        TimerHeading.Visibility = TimerOpen.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        TimerButton.Visibility = _entry is null ? Visibility.Collapsed : Visibility.Visible;
        TimerRow.Visibility = none ? Visibility.Collapsed : Visibility.Visible;

        var clock = _entry is not null && _harvestProblem is null;
        var running = clock && _entry is { Running: true };
        TimerDot.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        TimerState.FontSize = clock ? 16 : 12;
        TimerState.FontWeight = clock ? FontWeights.SemiBold : FontWeights.Normal;
        TimerState.Foreground = Paint(running ? "TimerRunning" : clock ? "Text" : "Quiet");
        TimerState.Text =
            _harvest is null ? "Right-click to connect"
            : _harvestProblem ?? _entry?.Clock(DateTimeOffset.UtcNow) ?? (none ? "" : "Loading…");
        // The time always stays on one line. Messages can take more.
        TimerState.TextWrapping = clock ? TextWrapping.NoWrap : TextWrapping.Wrap;
        FitTimer();
    }

    private bool _harvestOpening;

    private async void TimerOpen_Click(object sender, RoutedEventArgs e)
    {
        if (_harvestOpening) return;
        _harvestOpening = true;
        try
        {
            var command = _settings.HarvestCommand;
            // Off the bar's own thread, in case the browser is slow to answer.
            var (found, started) = await Task.Run(() =>
            {
                var window = HarvestWindow.Find();
                if (window is { } w) Opener.Raise(w.Window);
                return (window, window is null && HarvestWindow.Start(command));
            });
            Remember(found?.Command);
            if (found is null && !started) OpenWeb(await HarvestAddress());
        }
        catch (Exception ex) { App.Log(ex); Tell("Couldn’t open Harvest. " + ex.Message, TimerOpen); }
        finally { _harvestOpening = false; }
    }

    private async Task<string> HarvestAddress()
    {
        try
        {
            if (_harvest is { } client && await client.GetAddress() is { } a && Uri.TryCreate(a, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
                return u.AbsoluteUri;
        }
        catch (Exception ex) when (ex is HarvestException or HttpRequestException or TaskCanceledException) { }
        return "https://id.getharvest.com/";
    }

    /// <summary>Notes how to reopen the Harvest window while it's open, for when it isn't.</summary>
    private async void LearnHarvestWindow()
    {
        if (_harvest is null || _settings.HarvestCommand is not null) return;
        try { Remember((await Task.Run(HarvestWindow.Find))?.Command); }
        catch (Exception ex) { App.Log(ex); }
    }

    private void Remember(string? command)
    {
        if (command is null || command == _settings.HarvestCommand) return;
        _settings.HarvestCommand = command;
        _settings.Save();
    }

    private async void Timer_Click(object sender, RoutedEventArgs e)
    {
        if (_harvest is not { } client || _entry is not { } entry || _harvestChanging) return;
        // A check may be in progress. Its answer predates this click, so it's ignored.
        var turn = ++_harvestTurn;
        _harvestChecking = false;
        _harvestChanging = true;
        DrawTimer();
        await UseHarvest(turn, async () =>
        {
            if (entry.Running) return await client.Stop(entry.Id);
            // The list may be stale after midnight, so check that this is still today's task.
            var now = await client.GetCurrent(DateOnly.FromDateTime(DateTime.Now));
            return now is null || now.Running ? now : await client.Restart(now.Id);
        });
        if (turn != _harvestTurn) return;
        _harvestChanging = false;
        DrawTimer();
    }

    private void ConnectHarvest()
    {
        string? accepted = null;
        long account = 0;
        var dialog = new ConnectWindow("Connect Harvest",
            "On Harvest’s developer page, create a personal access token named “Edgebar”. Paste the token here.",
            "Open Harvest’s developer page", "https://id.getharvest.com/developers", _settings.HarvestTokenProtected is not null,
            async token =>
            {
                try
                {
                    var accounts = await HarvestClient.GetAccounts(Http, token);
                    if (accounts.Count == 0) return "That token has no Harvest time tracking account.";
                    var pick = accounts.Count == 1 ? accounts[0] : PickAccount(accounts);
                    if (pick is null) return "Choose which Harvest account to use.";
                    (accepted, account) = (token, pick.Id);
                    return null;
                }
                catch (HarvestException ex) { return ex.Message + "."; }
                catch (FormatException) { return "That doesn’t look like a Harvest token."; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return "Can’t reach Harvest. Check your connection and try again."; }
            }) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        (_settings.HarvestToken, _settings.HarvestAccount) = dialog.Disconnected ? (null, 0) : (accepted, account);
        _settings.Save();
        SetUpHarvest();
    }

    private static HarvestAccount? PickAccount(List<HarvestAccount> accounts)
    {
        foreach (var a in accounts)
            if (MessageBox.Show($"Use the Harvest account “{a.Name}”?", "Connect Harvest", MessageBoxButton.YesNo) == MessageBoxResult.Yes) return a;
        return null;
    }

    private void Highlight(Button b, bool on)
    {
        if (on) { b.Background = Paint("Accent"); b.Foreground = Paint("AccentText"); }
        else { b.Background = Paint("BoxButton"); b.ClearValue(ForegroundProperty); }
    }

    // ---- Clipboard ----

    private async void ClipboardChanged()
    {
        // Another program may still be holding the clipboard, so try a few times.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                object? got = Clipboard.ContainsText() ? Clipboard.GetText() : Clipboard.ContainsImage() ? Clipboard.GetImage() : null;
                if (got is string s && string.IsNullOrWhiteSpace(s)) return;
                if (got is null) return;
                if (got is BitmapSource p)
                {
                    if (p.CanFreeze) p.Freeze();
                    if (_ownPicture is { } own) { _clips.Remove(own); got = own; }
                }
                else _clips.RemoveAll(c => c is string t && t == (string)got);
                _ownPicture = null;
                _clips.Insert(0, got);
                if (_clips.Count > MaxClips) _clips.RemoveRange(MaxClips, _clips.Count - MaxClips);
                DrawClips();
                return;
            }
            catch (Exception ex) when (ex is COMException or ExternalException or OutOfMemoryException) { await Task.Delay(80); }
        }
    }

    private BitmapSource? _ownPicture;

    private void DrawClips()
    {
        Clips.Children.Clear();
        if (_clips.Count == 0) { Clips.Children.Add(Quiet("Nothing copied yet")); return; }
        foreach (var clip in _clips)
        {
            var label = clip is string s ? FirstLine(s) : clip is BitmapSource b ? $"Image, {b.PixelWidth} × {b.PixelHeight}" : "";
            var row = SmallRow(label, null);
            row.ToolTip = clip is string t ? (t.Length > 600 ? t[..600] + "…" : t) : "Click to copy again";
            row.Click += (_, _) =>
            {
                try
                {
                    if (clip is BitmapSource image) { _ownPicture = image; Clipboard.SetImage(image); }
                    else Clipboard.SetText((string)clip);
                }
                catch (Exception ex) when (ex is COMException or ExternalException) { _ownPicture = null; Tell("Another program is using the clipboard. Try again.", row); }
            };
            Clips.Children.Add(row);
        }
    }

    private static string FirstLine(string s)
    {
        var line = s.Split('\n').Select(x => x.Trim()).First(x => x.Length > 0);
        return line.Length > 120 ? line[..120] : line;
    }

    // ---- Downloads ----

    private void WatchDownloads()
    {
        var folder = Native.Downloads();
        if (!Directory.Exists(folder)) return;
        _watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName };
        _watcher.Created += (_, e) => Dispatcher.BeginInvoke(() => Arrived(e.FullPath));
        _watcher.Renamed += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            var known = _downloads.FindIndex(d => d.Path == e.OldFullPath);
            if (known >= 0) { _downloads[known] = (e.FullPath, _downloads[known].Arrived); DrawDownloads(); }
            else if (e.OldName is { } old && !LauncherList.IsFinishedDownload(Path.GetFileName(old))) Arrived(e.FullPath);
        });
        _watcher.Deleted += (_, _) => Dispatcher.BeginInvoke(DrawDownloads);
        _watcher.EnableRaisingEvents = true;
    }

    private void Arrived(string path)
    {
        if (!LauncherList.IsFinishedDownload(Path.GetFileName(path)) || !File.Exists(path)) return;
        _downloads.RemoveAll(d => d.Path == path);
        _downloads.Insert(0, (path, DateTime.UtcNow));
        DrawDownloads();
    }

    private void DrawDownloads()
    {
        var now = DateTime.UtcNow;
        _downloads.RemoveAll(d => now - d.Arrived >= DownloadLife || !File.Exists(d.Path));
        Downloads.Children.Clear();
        if (_downloads.Count == 0) { Downloads.Children.Add(Quiet("Nothing new")); return; }
        foreach (var (path, arrived) in _downloads.Take(MaxDownloads))
        {
            var age = now - arrived;
            var row = SmallRow(Path.GetFileName(path), age.TotalMinutes < 1 ? "now" : $"{(int)age.TotalMinutes} min");
            row.ToolTip = path;
            // Fades over the last three minutes.
            row.Opacity = Math.Clamp((DownloadLife - age).TotalMinutes / 3, 0.35, 1);
            row.Click += async (_, _) =>
            {
                if (await Opener.Open(new LauncherItem { Kind = ItemKind.File, Path = path }) is { } problem) Tell(problem, Downloads);
            };
            row.PreviewMouseLeftButtonDown += (_, e) => { _pressed = e.GetPosition(this); _pressedRow = row; };
            row.PreviewMouseMove += (_, e) =>
            {
                if (_pressedRow != row || e.LeftButton != MouseButtonState.Pressed || !MovedEnough(e)) return;
                _pressedRow = null;
                row.ReleaseMouseCapture();
                DragDrop.DoDragDrop(row, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                DrawDownloads();
            };
            Downloads.Children.Add(row);
        }
    }

    // ---- Shared pieces ----

    private TextBlock Quiet(string text) => new() { Text = text, Foreground = Paint("Quiet"), FontSize = 12, Margin = new Thickness(2, 0, 0, 2), TextWrapping = TextWrapping.Wrap };

    private Button SmallRow(string text, string? note)
    {
        var content = new DockPanel();
        if (note is not null)
        {
            var right = new TextBlock { Text = note, Foreground = Paint("Quiet"), FontSize = 12, Margin = new Thickness(6, 0, 0, 0) };
            DockPanel.SetDock(right, Dock.Right);
            content.Children.Add(right);
        }
        content.Children.Add(new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis });
        var row = new Button { Style = (Style)FindResource("Plain"), Margin = new Thickness(0, 0, 0, 2), Content = content };
        System.Windows.Automation.AutomationProperties.SetName(row, text);
        ToolTipService.SetPlacement(row, Inward);
        return row;
    }
}

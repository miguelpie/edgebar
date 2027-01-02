using System.Net;
using Edgebar.Core;
using Xunit;

public class CalendarTests
{
    private static readonly TimeZoneInfo LA = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
    // Wednesday, 1:35 PM in Los Angeles
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 21, 35, 0, TimeSpan.Zero);

    private static string Feed(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//t//t//EN\r\n" + string.Concat(events.Select((e, i) =>
            $"BEGIN:VEVENT\r\n{(e.Contains("UID:") ? "" : $"UID:{i}@t\r\n")}DTSTAMP:20260101T000000Z\r\n{e.Replace("\n", "\r\n")}\r\nEND:VEVENT\r\n")) + "END:VCALENDAR\r\n";

    private static Meeting? Next(params string[] events) => CalendarFeed.Next(CalendarFeed.Parse(Feed(events), Now), Now, LA);

    [Fact]
    public void PicksTheNextTimedEventAndItsLink()
    {
        var m = Next(
            "DTSTART;VALUE=DATE:20261230\nDTEND;VALUE=DATE:20261231\nSUMMARY:All day",
            "DTSTART:20261230T233000Z\nDTEND:20261231T000000Z\nSUMMARY:Later",
            "DTSTART;TZID=America/Los_Angeles:20261230T140000\nDTEND;TZID=America/Los_Angeles:20261230T143000\nSUMMARY:Design review\nX-GOOGLE-CONFERENCE:https://meet.google.com/abc-defg-hij");
        Assert.Equal("Design review", m!.Title);
        Assert.Equal("https://meet.google.com/abc-defg-hij", m.JoinUrl);
        Assert.Equal("2:00, in 25 min", CalendarFeed.Describe(m, Now, LA));
    }

    [Fact]
    public void ExpandsAWeeklyMeetingAcrossDaylightSaving()
    {
        var m = Next("DTSTART;TZID=America/Los_Angeles:20260701T140000\nDTEND;TZID=America/Los_Angeles:20260701T143000\nRRULE:FREQ=WEEKLY;BYDAY=WE\nSUMMARY:Weekly");
        Assert.Equal(new DateTimeOffset(2026, 12, 30, 22, 0, 0, TimeSpan.Zero), m!.Start);
    }

    [Fact]
    public void FollowsAMovedOccurrence()
    {
        const string series = "UID:s@t\nDTSTART;TZID=America/Los_Angeles:20261202T140000\nDTEND;TZID=America/Los_Angeles:20261202T143000\nRRULE:FREQ=WEEKLY\nSUMMARY:Weekly";
        const string moved = "UID:s@t\nRECURRENCE-ID;TZID=America/Los_Angeles:20261230T140000\nDTSTART;TZID=America/Los_Angeles:20261230T160000\nDTEND;TZID=America/Los_Angeles:20261230T163000\nSUMMARY:Weekly";
        var m = Next(series, moved);
        Assert.Equal(new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero), m!.Start);
    }

    [Fact]
    public void SkipsADeletedOccurrenceCancelledAndTomorrow() => Assert.Null(Next(
        "DTSTART;TZID=America/Los_Angeles:20261202T140000\nDTEND;TZID=America/Los_Angeles:20261202T143000\nRRULE:FREQ=WEEKLY\nEXDATE;TZID=America/Los_Angeles:20261230T140000\nSUMMARY:Weekly",
        "DTSTART:20261230T230000Z\nDTEND:20261230T233000Z\nSTATUS:CANCELLED\nSUMMARY:Off",
        "DTSTART:20261231T200000Z\nDTEND:20261231T203000Z\nSUMMARY:Tomorrow"));

    [Fact]
    public void KeepsAMeetingBrieflyAfterItStarts()
    {
        var m = Next("DTSTART:20261230T213000Z\nDTEND:20261230T220000Z\nSUMMARY:Now\nDESCRIPTION:Join https://acme.zoom.us/j/123?pwd=x\\nThanks");
        Assert.Equal("Started 5 min ago", CalendarFeed.Describe(m!, Now, LA));
        Assert.Equal("https://acme.zoom.us/j/123?pwd=x", m!.JoinUrl);
        Assert.Null(Next("DTSTART:20261230T212000Z\nDTEND:20261230T220000Z\nSUMMARY:Old"));
    }

    [Fact]
    public void HandlesABigCalendarQuickly()
    {
        var old = Enumerable.Range(0, 20000).Select(i => $"DTSTART:20{15 + i % 10}0{1 + i % 9}15T200000Z\nDTEND:20{15 + i % 10}0{1 + i % 9}15T203000Z\nSUMMARY:Old {i}");
        var feed = Feed([.. old, "DTSTART:20261230T220000Z\nDTEND:20261230T223000Z\nSUMMARY:Real"]);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("Real", CalendarFeed.Next(CalendarFeed.Parse(feed, Now), Now, LA)!.Title);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), clock.Elapsed.ToString());
    }
}

public class HarvestTests
{
    private sealed class Fake(Func<HttpRequestMessage, (HttpStatusCode, string)> reply) : HttpMessageHandler
    {
        public List<string> Calls = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
        {
            Calls.Add($"{r.Method} {r.RequestUri!.PathAndQuery}");
            var (code, body) = reply(r);
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
        }
    }

    private static string Entry(long id, string task, double hours, bool running, string updated) =>
        $$"""{"id":{{id}},"hours":{{hours}},"is_running":{{(running ? "true" : "false")}},"is_locked":false,"updated_at":"{{updated}}","task":{"id":1,"name":"{{task}}"},"project":{"id":2,"name":"P"},"client":{"id":3,"name":"C"} }""";

    private static readonly DateOnly Today = new(2026, 12, 30);

    [Fact]
    public async Task ShowsTheRunningEntryAndCountsUp()
    {
        var fake = new Fake(r => (HttpStatusCode.OK, r.RequestUri!.PathAndQuery.Contains("users/me") ? """{"id":7}"""
            : $$"""{"time_entries":[{{Entry(1, "CAD modeling", 1.7, true, "2026-12-30T20:00:00Z")}}]}"""));
        var e = await new HarvestClient(new HttpClient(fake), "t", 5).GetCurrent(Today);
        Assert.Equal(("P", "C"), (e!.Project, e.Client));
        Assert.Equal("CAD modeling", e!.Task);
        Assert.Equal("1:42", e.Clock(e.Fetched));
        Assert.Equal("1:52", e.Clock(e.Fetched.AddMinutes(10)));
        Assert.Contains(fake.Calls, c => c.Contains("user_id=7"));
    }

    [Fact]
    public async Task FallsBackToTheLastEntryUsedToday()
    {
        var fake = new Fake(r => (HttpStatusCode.OK, r.RequestUri!.PathAndQuery switch
        {
            var p when p.Contains("users/me") => """{"id":7}""",
            var p when p.Contains("is_running") => """{"time_entries":[]}""",
            _ => $$"""{"time_entries":[{{Entry(1, "Old", 1, false, "2026-12-30T16:00:00Z")}},{{Entry(2, "Latest", 2, false, "2026-12-30T20:00:00Z")}}]}"""
        }));
        var e = await new HarvestClient(new HttpClient(fake), "t", 5).GetCurrent(Today);
        Assert.Equal("Latest", e!.Task);
        Assert.False(e.Running);
        Assert.Equal("2:00", e.Clock(e.Fetched.AddHours(3)));
        Assert.Contains(fake.Calls, c => c.Contains("from=2026-12-30&to=2026-12-30"));
    }

    [Fact]
    public async Task StopsWithTheRightRequest()
    {
        var fake = new Fake(_ => (HttpStatusCode.OK, Entry(9, "T", 1, false, "2026-12-30T16:00:00Z")));
        await new HarvestClient(new HttpClient(fake), "t", 5).Stop(9);
        Assert.Equal("PATCH /v2/time_entries/9/stop", fake.Calls.Single());
    }

    [Fact]
    public async Task PassesOnHowLongToWait()
    {
        var http = new HttpClient(new Throttled());
        var ex = await Assert.ThrowsAsync<HarvestException>(() => new HarvestClient(http, "t", 5).GetCurrent(Today));
        Assert.Equal(TimeSpan.FromSeconds(12), ex.RetryAfter);
    }

    private sealed class Throttled : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var reply = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            reply.Headers.Add("Retry-After", "12");
            return Task.FromResult(reply);
        }
    }

    [Fact]
    public async Task ExplainsABadToken()
    {
        var fake = new Fake(_ => (HttpStatusCode.Unauthorized, ""));
        await Assert.ThrowsAsync<HarvestException>(() => new HarvestClient(new HttpClient(fake), "t", 5).GetCurrent(Today));
    }
}

public class ListTests
{
    private static LauncherItem F(string p) => new() { Kind = ItemKind.Folder, Path = p };

    [Theory]
    [InlineData(@"P:\Projects\Client A", "Client A")]
    [InlineData(@"P:\Projects\Client A\", "Client A")]
    [InlineData(@"\\server\share", "share")]
    [InlineData(@"C:\a\Budget.xlsx", "Budget.xlsx")]
    [InlineData(@"P:\", @"P:\")]
    public void Names(string path, string name) => Assert.Equal(name, LauncherList.DisplayName(path));

    [Fact]
    public void InsertsInOrderWithoutDuplicates()
    {
        var l = new List<LauncherItem> { F("a"), F("b"), F("c") };
        l[0].Color = FolderColor.Rose;
        LauncherList.Insert(l, 2, [F("A"), F("x")]);
        Assert.Equal("b,a,x,c", string.Join(",", l.Select(i => i.Path)));
        Assert.Equal(FolderColor.Rose, l[1].Color);
    }

    [Fact]
    public void Moves()
    {
        var l = new List<LauncherItem> { F("a"), F("b"), F("c") };
        LauncherList.Move(l, l[0], 3);
        Assert.Equal("b,c,a", string.Join(",", l.Select(i => i.Path)));
        LauncherList.Move(l, l[2], 0);
        Assert.Equal("a,b,c", string.Join(",", l.Select(i => i.Path)));
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(12, -1)]
    [InlineData(23, 1)]
    [InlineData(25, 1)]
    [InlineData(38, -1)]
    [InlineData(200, 2)]
    public void RefusesTheMiddleOfARow(double y, int expected) =>
        Assert.Equal(expected, LauncherList.DropIndex([(0, 24, false), (26, 24, false)], y, false));

    [Theory]
    [InlineData("a.pdf", true)]
    [InlineData("Unconfirmed 1.crdownload", false)]
    [InlineData("x.part", false)]
    [InlineData("desktop.ini", false)]
    public void SpotsUnfinishedDownloads(string name, bool done) => Assert.Equal(done, LauncherList.IsFinishedDownload(name));
}

public class BackupTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private string File_ => Path.Combine(_folder, "settings.json");
    private string[] Copies => Directory.Exists(Path.Combine(_folder, "backups")) ? Directory.GetFiles(Path.Combine(_folder, "backups")) : [];
    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData(null)]
    [InlineData("1.2.0")]
    public void CopiesWhenAnotherVersionWroteTheFile(string? savedBy)
    {
        File.WriteAllText(File_, "mine");
        Assert.True(SettingsBackup.Copy(File_, savedBy, "1.3.0", new DateTime(2026, 12, 30, 15, 4, 5)));
        Assert.Equal("settings 2026-12-30 150405 before 1.3.0.json", Path.GetFileName(Copies.Single()));
        Assert.Equal("mine", File.ReadAllText(Copies.Single()));
        Assert.Equal("mine", File.ReadAllText(File_));
    }

    [Fact]
    public void SkipsTheSameVersionAndAFirstInstall()
    {
        Assert.False(SettingsBackup.Copy(File_, null, "1.3.0", DateTime.Now));
        File.WriteAllText(File_, "mine");
        Assert.False(SettingsBackup.Copy(File_, "1.3.0", "1.3.0", DateTime.Now));
        Assert.Empty(Copies);
    }

    // ---- Places with no file path ----

    // One item: This PC, inside the desktop, whose own list is empty.
    private static byte[] Drag(byte[] parent, params byte[][] items)
    {
        var data = new List<byte>(BitConverter.GetBytes(items.Length));
        var at = 4 + 4 * (items.Length + 1);
        foreach (var part in items.Prepend(parent)) { data.AddRange(BitConverter.GetBytes(at)); at += part.Length; }
        foreach (var part in items.Prepend(parent)) data.AddRange(part);
        return [.. data];
    }

    [Fact]
    public void ReadsDraggedPlaces()
    {
        Assert.Equal([[4, 0, 7, 8, 0, 0]], ShellIdList.Read(Drag([0, 0], [4, 0, 7, 8, 0, 0])));
        Assert.Equal([[3, 0, 1, 4, 0, 7, 8, 0, 0], [3, 0, 1, 3, 0, 9, 0, 0]],
            ShellIdList.Read(Drag([3, 0, 1, 0, 0], [4, 0, 7, 8, 0, 0], [3, 0, 9, 0, 0])));
    }

    [Fact]
    public void IgnoresDamagedDragData()
    {
        var good = Drag([0, 0], [4, 0, 7, 8, 0, 0]);
        for (var length = 0; length < good.Length; length++) Assert.Empty(ShellIdList.Read(good.AsSpan(0, length)));
        Assert.Empty(ShellIdList.Read([255, 255, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Empty(ShellIdList.Read(Drag([0, 0], [1, 0, 0, 0])));
    }

    [Fact]
    public void PlacesUseTheirWindowsName()
    {
        const string pc = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        Assert.True(LauncherItem.IsPlace(pc));
        Assert.False(LauncherItem.IsPlace(@"C:\Projects"));
        Assert.Equal("This PC", new LauncherItem { Path = pc, Name = "This PC" }.Title);
        Assert.Equal("Projects", new LauncherItem { Path = @"C:\Projects" }.Title);
        Assert.DoesNotContain("Name", System.Text.Json.JsonSerializer.Serialize(new LauncherItem { Path = @"C:\Projects" }));
    }
}

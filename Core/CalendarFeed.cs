using System.Text;
using System.Text.RegularExpressions;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace LauncherBar.Core;

public sealed record Meeting(string Title, DateTimeOffset Start, DateTimeOffset End, string? JoinUrl);

/// <summary>Reads a calendar's private iCal feed and works out the day's timed events.</summary>
public static partial class CalendarFeed
{
    /// <summary>How long a meeting stays up after it starts, so you can still join late.</summary>
    public static readonly TimeSpan JoinGrace = TimeSpan.FromMinutes(10);

    public static List<Meeting> Parse(string ics, DateTimeOffset now)
    {
        var from = now.AddDays(-1).UtcDateTime;
        var to = now.AddDays(2).UtcDateTime;
        var calendar = Ical.Net.Calendar.Load(Trim(ics, from, to));
        var found = new List<Meeting>();
        if (calendar is null) return found;

        var occurrences = calendar.GetOccurrences<CalendarEvent>(new CalDateTime(from, "UTC"))
            .TakeWhile(o => o.Period.StartTime.AsUtc < to);
        foreach (var o in occurrences)
        {
            if (o.Source is not CalendarEvent e || e.IsAllDay || !o.Period.StartTime.HasTime) continue;
            if (string.Equals(e.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
            var start = new DateTimeOffset(o.Period.StartTime.AsUtc, TimeSpan.Zero);
            var end = o.Period.EffectiveEndTime is { } t ? new DateTimeOffset(t.AsUtc, TimeSpan.Zero) : start;
            var title = string.IsNullOrWhiteSpace(e.Summary) ? "Busy" : e.Summary.Trim();
            found.Add(new Meeting(title, start, end, FindLink(e)));
        }
        return found.OrderBy(m => m.Start).ToList();
    }

    /// <summary>The next meeting today, including one that only just started.</summary>
    public static Meeting? Next(IEnumerable<Meeting> meetings, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        return meetings.Where(m => m.Start > now - JoinGrace && (m.End > now || m.Start >= now)
                                   && TimeZoneInfo.ConvertTime(m.Start, zone).Date == today)
            .MinBy(m => m.Start);
    }

    public static string Describe(Meeting m, DateTimeOffset now, TimeZoneInfo zone)
    {
        var minutes = (int)Math.Ceiling((m.Start - now).TotalMinutes);
        if (minutes < 0) return $"Started {-minutes} min ago";
        if (minutes == 0) return "Starting now";
        if (minutes <= 5) return $"Starts in {minutes} min";
        var clock = TimeZoneInfo.ConvertTime(m.Start, zone).ToString("h:mm", System.Globalization.CultureInfo.InvariantCulture);
        if (minutes < 60) return $"{clock}, in {minutes} min";
        return minutes % 60 == 0 ? $"{clock}, in {minutes / 60} hr" : $"{clock}, in {minutes / 60} hr {minutes % 60} min";
    }

    private static string? FindLink(CalendarEvent e)
    {
        var google = e.Properties["X-GOOGLE-CONFERENCE"]?.Value?.ToString();
        foreach (var text in new[] { google, e.Location, e.Url?.ToString(), e.Description })
            if (text is not null && MeetingLink().Match(text) is { Success: true } m)
                return System.Net.WebUtility.HtmlDecode(m.Value);
        return null;
    }

    [GeneratedRegex(@"https://(?:meet\.google\.com|(?:[\w-]+\.)*zoom\.us/(?:j|my|w)|teams\.microsoft\.com/(?:l/meetup-join|meet)|teams\.live\.com/meet|(?:[\w-]+\.)+webex\.com)/[^\s<>""\\]+", RegexOptions.IgnoreCase)]
    private static partial Regex MeetingLink();

    /// <summary>
    /// Feeds hold years of history. Drops one-off events that are nowhere near today before the
    /// full parse. Repeating events and their exceptions are always kept.
    /// </summary>
    internal static string Trim(string ics, DateTime from, DateTime to)
    {
        var kept = new StringBuilder(ics.Length / 4);
        var block = new StringBuilder();
        bool inEvent = false, repeating = false;
        DateTime? start = null;
        foreach (var raw in ics.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line == "BEGIN:VEVENT") { inEvent = true; repeating = false; start = null; block.Clear(); }
            if (!inEvent) { kept.Append(line).Append("\r\n"); continue; }
            block.Append(line).Append("\r\n");
            if (line.StartsWith("RRULE") || line.StartsWith("RDATE") || line.StartsWith("RECURRENCE-ID")) repeating = true;
            if (line.StartsWith("DTSTART") && DateDigits().Match(line) is { Success: true } d &&
                DateTime.TryParseExact(d.Groups[1].Value, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var parsed))
                start = parsed;
            if (line != "END:VEVENT") continue;
            inEvent = false;
            if (repeating || start is null || (start > from.AddDays(-2) && start < to.AddDays(2))) kept.Append(block);
        }
        return kept.ToString();
    }

    [GeneratedRegex(@":(\d{8})")]
    private static partial Regex DateDigits();
}

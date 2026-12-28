using System.Net;
using System.Text;
using Cowlook.Client.Core.Services.Calendars;

namespace Cowlook.Client.Services;

/// <summary>
/// Makes a page for paper out of what the calendar shows (specs/ui-05, section 4.5). A month is a table with a cell for each day, everything
/// else a list of days, because hours without anything in them only cost paper.
/// </summary>
internal static class CalendarPrint
{
    private const string Style = """
        body{font:10pt/1.4 Arial,sans-serif;color:#000;margin:0}
        h2{font-size:12pt;margin:14pt 0 4pt;border-bottom:1px solid #999;break-after:avoid}
        table{border-collapse:collapse;width:100%}
        .days td{padding:2pt 8pt 2pt 0;vertical-align:top}.days tr{break-inside:avoid}.days td:first-child{width:96pt;white-space:nowrap}
        .days small{display:block;color:#444}
        .month{table-layout:fixed}.month th,.month td{border:1px solid #999;padding:3pt;text-align:left;vertical-align:top;overflow-wrap:anywhere}
        .month td{height:72pt}.month tr{break-inside:avoid}.month p{margin:0;font-size:8pt}.month .other{color:#777}
        .off{text-decoration:line-through}
        """;

    /// <param name="month">The month that is meant, for the view of a month. Days beside it are grey.</param>
    /// <param name="nameOf">The calendar of an event, or null if it is not worth saying.</param>
    public static string Create(MailText text, IReadOnlyList<DateOnly> days, IReadOnlyList<CalendarItem> items, int? month, Func<CalendarItem, string?> nameOf)
    {
        var sorted = items.Order(Comparer<CalendarItem>.Create(CalendarItem.Compare)).ToArray();
        var page = new StringBuilder("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><style>").Append(Style)
            .Append(month is null ? "@page{margin:15mm}" : "@page{size:landscape;margin:10mm}").Append("</style></head><body>");
        if (month is { } shown)
        {
            WriteMonth(page, text, days, sorted, shown);
        }
        else
        {
            WriteDays(page, text, days, sorted, nameOf);
        }

        return page.Append("</body></html>").ToString();
    }

    private static void WriteDays(StringBuilder page, MailText text, IReadOnlyList<DateOnly> days, CalendarItem[] items, Func<CalendarItem, string?> nameOf)
    {
        foreach (var day in days)
        {
            CalendarItem[] today = [.. items.Where(item => item.IsOn(day)).OrderByDescending(item => item.IsBar)];
            if (today.Length == 0)
            {
                continue;
            }

            page.Append("<h2>").Append(Encode(text.Date(day, "long"))).Append("</h2><table class=\"days\">");
            foreach (var item in today)
            {
                string?[] more = [item.Event.Location, item.Event is { HasAttendees: true, Organizer: { } organizer } ? organizer.Name ?? organizer.Address : null, nameOf(item)];
                page.Append("<tr><td>").Append(Encode(TimesOn(text, item, day))).Append("</td><td>").Append(Title(text, item));
                if (string.Join(" · ", more.Where(part => !string.IsNullOrWhiteSpace(part))) is { Length: > 0 } line)
                {
                    page.Append("<small>").Append(Encode(line)).Append("</small>");
                }

                page.Append("</td></tr>");
            }

            page.Append("</table>");
        }

        if (items.Length == 0)
        {
            page.Append("<p>").Append(Encode(text["Calendar.AgendaEmpty"])).Append("</p>");
        }
    }

    private static void WriteMonth(StringBuilder page, MailText text, IReadOnlyList<DateOnly> days, CalendarItem[] items, int month)
    {
        page.Append("<table class=\"month\"><tr>");
        foreach (var day in days.Take(7))
        {
            page.Append("<th>").Append(Encode(day.ToString("dddd", text.Culture))).Append("</th>");
        }

        page.Append("</tr>");
        foreach (var week in days.Chunk(7))
        {
            page.Append("<tr>");
            foreach (var day in week)
            {
                page.Append(day.Month == month ? "<td>" : "<td class=\"other\">").Append(Encode(day.Day == 1 ? day.ToString("d MMM", text.Culture) : text.Number(day.Day)));
                foreach (var item in items.Where(item => item.IsOn(day)).OrderByDescending(item => item.IsBar))
                {
                    page.Append("<p>").Append(item.IsBar || item.FirstDay != day ? "" : Encode(text.Time(item.Start)) + " ").Append(Title(text, item)).Append("</p>");
                }

                page.Append("</td>");
            }

            page.Append("</tr>");
        }

        page.Append("</table>");
    }

    private static string Title(MailText text, CalendarItem item) =>
        $"<strong{(item.Event.Status == "cancelled" || item.Event.MyResponse == "declined" ? " class=\"off\"" : "")}>{Encode(text.TitleOf(item.Event))}</strong>";

    /// <summary>Of an event over several days only what belongs to this one.</summary>
    private static string TimesOn(MailText text, CalendarItem item, DateOnly day) => (item.Event.IsAllDay, item.FirstDay == day, item.LastDay == day) switch
    {
        (true, _, _) or (_, false, false) => text["Calendar.AllDayWord"],
        (_, true, true) => item.End == item.Start ? text.Time(item.Start) : $"{text.Time(item.Start)} – {text.Time(item.End)}",
        (_, true, _) => $"{text.Time(item.Start)} –",
        _ => $"– {text.Time(item.End)}"
    };

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}

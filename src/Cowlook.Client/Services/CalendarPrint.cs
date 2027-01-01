using System.Globalization;
using System.Net;
using System.Text;
using Cowlook.Client.Core.Services.Calendars;

namespace Cowlook.Client.Services;

/// <summary>
/// Makes sheets of paper out of the calendar (specs/ui-05, section 4.5): days and weeks with their hours, a month with its weeks, or a list.
/// Places come from the layouts of the screen. Lines and frames are borders, because browsers leave out backgrounds.
/// </summary>
internal static class CalendarPrint
{
    // Millimetres. A sheet fits on A4 and on Letter within margins of 10 mm, so nobody has to say which paper there is.
    private const double Head = 20, LaneHeight = 4.2, ShortestHours = 110, DayNumber = 5, NoteHeight = 3.6;
    private const int MaxLanes = 10;

    private const string Style = """
        :root{color-scheme:only light}
        *{box-sizing:border-box}
        body{font:8pt/3.4mm Arial,sans-serif;color:#000;background:#fff;margin:0;overflow-wrap:anywhere}
        header{display:flex;justify-content:space-between;gap:6mm;border-block-end:1px solid #000;padding-block-end:1.5mm;margin-block-end:2mm}
        h1{font-size:14pt;line-height:6mm;margin:0;flex:none;max-inline-size:60%}
        header p{margin:0;text-align:end;display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;overflow:hidden}
        .key{display:inline-block;inline-size:2.4mm;block-size:2.4mm;border:1px solid #000;margin-inline:1.5mm .6mm}
        h2{font-size:11pt;line-height:5mm;margin:5mm 0 1mm;border-block-end:1px solid #999;break-after:avoid}
        .sheet{break-after:page}.sheet:last-child{break-after:auto}
        .sheet:not(.list){display:flex;flex-direction:column;min-block-size:var(--height)}
        .row{display:grid;grid-template-columns:var(--gutter) repeat(var(--days),minmax(0,1fr))}
        .heads{font-weight:bold;text-align:center;line-height:5mm}.heads>*{overflow:hidden;white-space:nowrap;text-overflow:ellipsis}
        .row>span:first-child{font-weight:normal;font-size:7pt;text-align:start;overflow:hidden}
        .lane{grid-auto-rows:4.2mm;border-block-start:1px solid #000;min-block-size:4.2mm}
        .cell{border-inline-start:1px solid #888;grid-row:1/-1}.cell:last-of-type{border-inline-end:1px solid #888}
        .time{position:relative;flex:1 0 110mm;grid-template-rows:minmax(0,1fr);border-block:1px solid #000}
        .gutter,.day{position:relative}.gutter span{position:absolute;inset-inline-start:0;font-size:7pt;padding-block-start:.3mm}
        .day{border-inline-start:1px solid #888}.day:last-child{border-inline-end:1px solid #888}
        .line{position:absolute;inset-inline:0;border-block-start:1px solid #aaa}.half{border-block-start:1px dotted #ccc;inset-inline-start:var(--gutter)}
        .event{overflow:hidden;background:#fff;border:1px solid #000;border-inline-start-width:1mm;padding-inline:.7mm}
        .tentative{border-inline-start-style:dashed}.free{border-inline-start-style:dotted}
        .card{position:absolute}.text{display:-webkit-box;-webkit-box-orient:vertical;overflow:hidden}
        .bar,.chip{margin:0 .4mm .4mm;line-height:3.2mm;white-space:nowrap;text-overflow:ellipsis;min-inline-size:0;position:relative}
        .chip{border-color:transparent;border-inline-start-color:#000}
        .more{padding-inline:1mm}
        .before{border-inline-start:0;margin-inline-start:0}.after{border-inline-end:0;margin-inline-end:0}
        .week{flex:1 0 auto;grid-auto-rows:3.7mm;border-block-start:1px solid #888;font-size:7.5pt}.week:last-of-type{border-block-end:1px solid #888}
        .week .cell{padding:.5mm 1mm}.other{color:#666}
        .single{font-size:9pt;line-height:4mm}
        .lock{inline-size:2.6mm;block-size:2.6mm;vertical-align:-.3mm;margin-inline-end:.5mm;fill:none;stroke:#000;stroke-width:2.4}
        .off{text-decoration:line-through}
        .notes{margin-block-start:2mm}.notes ul{margin:0;padding:0;list-style:none;columns:60mm;column-gap:5mm}.notes li{break-inside:avoid}
        table{border-collapse:collapse;inline-size:100%;font-size:10pt;line-height:4.6mm}td{padding:.7mm 3mm .7mm 0;vertical-align:top}tr{break-inside:avoid}
        td:first-child{inline-size:36mm;white-space:nowrap}small{display:block;color:#444}
        .colour td:last-child{padding-inline-start:2mm;border-inline-start:1mm solid var(--cl-swatch-accent,#fff)}
        .colour :is(.event,.key){print-color-adjust:exact;-webkit-print-color-adjust:exact;background:var(--cl-swatch-bg-subtle);border-color:var(--cl-swatch-stroke);border-inline-start-color:var(--cl-swatch-accent)}
        .colour .chip{background:none;border-color:transparent;border-inline-start-color:var(--cl-swatch-accent)}.colour .key{background:var(--cl-swatch-accent)}
        @media screen{.sheet{padding:10mm;border-block-end:1px dashed #888}.sheet:not(.list){min-block-size:calc(var(--height) + 20mm)}}
        """;

    public static string Create(MailText text, PrintJob job)
    {
        var options = job.Options;
        var sides = options.IsLandscape ? "landscape" : "portrait";
        var page = new StringBuilder("<!DOCTYPE html><html lang=\"").Append(text.Language).Append("\"><head><meta charset=\"utf-8\"><style>").Append(Style)
            .Append("@page{size:").Append(sides).Append(";margin:10mm}</style></head><body class=\"").Append(sides).Append(options.IsColoured ? " colour" : "")
            .Append("\" style=\"--height:").Append(Number(HeightOf(options))).Append("mm\">");
        foreach (var sheet in job.Pages)
        {
            var isList = options.View == CalendarView.Agenda;
            page.Append(isList ? "<section class=\"sheet list\">" : "<section class=\"sheet\">");
            WriteHead(page, text, job, sheet);
            CalendarItem[] items = [.. job.Items.Where(item => item.FirstDay <= sheet.Days[^1] && item.LastDay >= sheet.Days[0]).Order(Comparer<CalendarItem>.Create(CalendarItem.Compare))];
            if (isList)
            {
                WriteDays(page, text, job, sheet.Days, items);
            }
            else if (options.View == CalendarView.Month)
            {
                WriteMonth(page, text, job, sheet, items);
            }
            else
            {
                WriteHours(page, text, job, sheet.Days, items);
            }

            page.Append("</section>");
        }

        return page.Append("</body></html>").ToString();
    }

    private static double HeightOf(PrintOptions options) => options.IsLandscape ? 188 : 257;

    private static void WriteHead(StringBuilder page, MailText text, PrintJob job, PrintPage sheet)
    {
        page.Append("<header><h1>").Append(Encode(text.RangeTitle(job.Options.View, sheet.Anchor, sheet.Days))).Append("</h1><p><strong>").Append(Encode(job.Person)).Append("</strong><br>");
        foreach (var (index, calendar) in job.Calendars.Index())
        {
            page.Append(job.Options.IsColoured ? $"<span class=\"key\" style=\"{Swatch.Style(calendar.Color)}\"></span>" : index > 0 ? ", " : "").Append(Encode(calendar.Name));
        }

        page.Append(job.IsFiltered ? $"<br>{Encode(text["Calendar.Print.filtered"])}" : "").Append("</p></header>");
    }

    private static void WriteHours(StringBuilder page, MailText text, PrintJob job, IReadOnlyList<DateOnly> days, CalendarItem[] items)
    {
        var (first, last) = (job.Options.FirstHour, job.Options.LastHour);
        var minutes = (last - first) * 60;
        var lane = LaneLayout.Arrange(items.Where(item => item.IsBar), days, MaxLanes);
        var notes = new List<(DateOnly Day, CalendarItem Item)>(FindHidden(items.Where(item => item.IsBar), lane, days));
        CalendarItem[] timed = [.. items.Where(item => !item.IsBar)];

        // What stands below the hours takes room from them. Counting it roughly is enough, the lines on the paper stretch.
        var isSingle = days.Count == 1;
        var outsideCount = days.Sum(day => { PrintPlan.CutToHours(timed, day, first, last, 1, out var others); return others.Count; });
        var below = notes.Count + outsideCount is > 0 and var count ? 5 + (Math.Ceiling(count / 3.0) * NoteHeight) : 0;
        var height = Math.Max(ShortestHours, HeightOf(job.Options) - Head - (Math.Max(1, lane.LaneCount) * LaneHeight) - below);
        var lineHeight = isSingle ? 4 : 3.4;
        var shortest = (int)Math.Ceiling((lineHeight + .6) * minutes / height);
        var byKey = timed.ToDictionary(item => item.Key);

        page.Append("<div class=\"row heads\" style=\"").Append(Columns(days.Count, 15)).Append("\"><span>")
            .Append(job.Preferences.ShowWeekNumbers ? Encode(text.Say("WeekShort", CalendarDays.WeekNumber(days[0], job.Preferences.FirstDay(text.Culture)))) : "").Append("</span>");
        foreach (var day in days)
        {
            page.Append("<div>").Append(Encode($"{day.ToString(isSingle ? "dddd" : "ddd", text.Culture)} {text.Number(day.Day)}")).Append("</div>");
        }

        page.Append("</div><div class=\"row lane\" style=\"").Append(Columns(days.Count, 15)).Append(Invariant($"grid-template-rows:repeat({Math.Max(1, lane.LaneCount)},4.2mm)")).Append("\"><span>").Append(Encode(text["Calendar.AllDayWord"])).Append("</span>");
        for (var index = 0; index < days.Count; index++)
        {
            page.Append(Invariant($"<i class=\"cell\" style=\"grid-column:{index + 2}\"></i>"));
        }

        foreach (var bar in lane.Bars)
        {
            WriteBar(page, text, job, bar, 2, 1);
        }

        WriteMore(page, lane, 1);
        page.Append("</div><div class=\"row time\" style=\"").Append(Columns(days.Count, 15)).Append("\">");
        for (var hour = first; hour < last; hour++)
        {
            var top = 100.0 * (hour - first) / (last - first);
            page.Append(hour == first ? "" : $"<i class=\"line\" style=\"inset-block-start:{Number(top)}%\"></i>").Append("<i class=\"line half\" style=\"inset-block-start:").Append(Number(top + (50.0 / (last - first)))).Append("%\"></i>");
        }

        page.Append("<div class=\"gutter\">");
        for (var hour = first; hour < last; hour++)
        {
            page.Append("<span style=\"inset-block-start:").Append(Number(100.0 * (hour - first) / (last - first))).Append("%\">").Append(Encode(text.Time(new DateTime(2000, 1, 1, hour, 0, 0)))).Append("</span>");
        }

        page.Append("</div>");
        foreach (var day in days)
        {
            page.Append("<div class=\"day\">");
            var layout = DayLayout.Arrange(PrintPlan.CutToHours(timed, day, first, last, shortest, out var outside), day, shortest);
            foreach (var placed in layout.Events)
            {
                var (top, size) = (100.0 * (placed.Start - (first * 60)) / minutes, 100.0 * (placed.End - placed.Start) / minutes);
                var item = byKey[placed.Item.Key];
                var lines = Math.Max(1, (int)(((size * height / 100) - .5) / lineHeight));
                page.Append("<div class=\"event card ").Append(Look(item)).Append(isSingle ? " single" : "").Append("\" style=\"").Append(ColourOf(job, item))
                    .Append(Invariant($"inset-block-start:{top:0.###}%;block-size:calc({size:0.###}% - 1px);inset-inline-start:{100.0 * placed.Column / placed.ColumnCount:0.###}%;inline-size:calc({100.0 * placed.Span / placed.ColumnCount:0.###}% - 1px)"))
                    .Append(Invariant($"\"><div class=\"text\" style=\"-webkit-line-clamp:{lines}\">")).Append(Title(text, item)).Append(' ').Append(Encode(TimesOn(text, item, day))).Append(Place(job, item, " · ")).Append("</div></div>");
            }

            foreach (var hidden in layout.Hidden)
            {
                page.Append(Invariant($"<div class=\"card more\" style=\"inset-block-start:{100.0 * (hidden.Start - (first * 60)) / minutes:0.###}%;inset-inline-start:{100.0 * hidden.Column / hidden.ColumnCount:0.###}%\">+{hidden.Items.Count}</div>"));
            }

            notes.AddRange(outside.Concat(layout.Hidden.SelectMany(hidden => hidden.Items).Select(item => byKey[item.Key])).Order(Comparer<CalendarItem>.Create(CalendarItem.Compare)).Select(item => (day, item)));
            page.Append("</div>");
        }

        page.Append("</div>");
        WriteNotes(page, text, job, notes);
    }

    private static void WriteMonth(StringBuilder page, MailText text, PrintJob job, PrintPage sheet, CalendarItem[] items)
    {
        var weeks = sheet.Days.Chunk(7).ToArray();
        var gutter = job.Preferences.ShowWeekNumbers ? 7 : 0;
        int[] needed = [.. weeks.Select(week => LaneLayout.Arrange(items, week, int.MaxValue).LaneCount)];
        var capacity = CapacityOf(needed, HeightOf(job.Options) - Head - (weeks.Length * DayNumber));
        var notes = new List<(DateOnly Day, CalendarItem Item)>();
        page.Append("<div class=\"row heads\" style=\"").Append(Columns(7, gutter)).Append("\"><span></span>");
        foreach (var day in sheet.Days.Take(7))
        {
            page.Append("<div>").Append(Encode(day.ToString("dddd", text.Culture))).Append("</div>");
        }

        page.Append("</div>");
        foreach (var week in weeks)
        {
            var layout = LaneLayout.Arrange(items, week, capacity);
            page.Append("<div class=\"row week\" style=\"").Append(Columns(7, gutter)).Append(Invariant($"grid-template-rows:4.6mm repeat({Math.Max(1, layout.LaneCount)},3.7mm) 1fr\"><span>"))
                .Append(job.Preferences.ShowWeekNumbers ? text.Number(CalendarDays.WeekNumber(week[0], week[0].DayOfWeek)) : "").Append("</span>");
            foreach (var (index, day) in week.Index())
            {
                page.Append(Invariant($"<div class=\"cell{(day.Month == sheet.Anchor.Month ? "" : " other")}\" style=\"grid-column:{index + 2}\">")).Append(Encode(day.Day == 1 ? day.ToString("d MMM", text.Culture) : text.Number(day.Day))).Append("</div>");
            }

            foreach (var bar in layout.Bars)
            {
                WriteBar(page, text, job, bar, 2, 2);
            }

            WriteMore(page, layout, 2);
            notes.AddRange(FindHidden(items, layout, week));
            page.Append("</div>");
        }

        WriteNotes(page, text, job, notes);
    }

    /// <summary>How many events each week may put below each other. Weeks with little in them leave their room to the others.</summary>
    private static int CapacityOf(int[] needed, double height)
    {
        var capacity = Math.Max(1, needed.Max());
        var room = height;
        while (capacity > 1 && needed.Sum(lanes => Math.Min(lanes, capacity)) * 3.7 > room)
        {
            // The rest stands below the month and needs some room as well.
            room = height - 30;
            capacity--;
        }

        return capacity;
    }

    /// <summary>What a layout had no room for, each once and at its first day in this row.</summary>
    private static IEnumerable<(DateOnly Day, CalendarItem Item)> FindHidden(IEnumerable<CalendarItem> items, LaneLayout layout, IReadOnlyList<DateOnly> days)
    {
        var drawn = layout.Bars.Select(bar => bar.Item.Key).ToHashSet();
        return items.Where(item => !drawn.Contains(item.Key)).Select(item => (Days: days.Where(item.IsOn).ToArray(), item)).Where(entry => entry.Days.Length > 0).Select(entry => (entry.Days[0], entry.item)).OrderBy(entry => entry.Item1);
    }

    private static void WriteBar(StringBuilder page, MailText text, PrintJob job, PlacedBar bar, int firstColumn, int firstRow)
    {
        var item = bar.Item;
        page.Append("<div class=\"event ").Append(item.IsBar || bar.DayCount > 1 ? "bar " : "chip ").Append(Look(item)).Append(bar.IsCutBefore ? " before" : "").Append(bar.IsCutAfter ? " after" : "").Append("\" style=\"").Append(ColourOf(job, item))
            .Append(Invariant($"grid-column:{bar.FirstDay + firstColumn}/span {bar.DayCount};grid-row:{bar.Lane + firstRow}\">")).Append(item.Event.IsAllDay || bar.IsCutBefore ? "" : $"{Encode(text.Time(item.Start))} ")
            .Append(Title(text, item)).Append(Place(job, item, ", ")).Append("</div>");
    }

    /// <summary>In the lane that the layout has kept free for it.</summary>
    private static void WriteMore(StringBuilder page, LaneLayout layout, int firstRow)
    {
        foreach (var (index, count) in layout.Hidden.Index().Where(entry => entry.Item > 0))
        {
            page.Append(Invariant($"<div class=\"chip more\" style=\"grid-column:{index + 2};grid-row:{layout.LaneCount - 1 + firstRow}\">+{count}</div>"));
        }
    }

    /// <summary>Nothing disappears from the paper without a word: what lies outside of the hours or had no room is named below.</summary>
    private static void WriteNotes(StringBuilder page, MailText text, PrintJob job, List<(DateOnly Day, CalendarItem Item)> notes)
    {
        if (notes.Count == 0)
        {
            return;
        }

        page.Append("<div class=\"notes\"><strong>").Append(Encode(text["Calendar.Print.others"])).Append("</strong><ul>");
        foreach (var (day, item) in notes.OrderBy(entry => entry.Day))
        {
            page.Append("<li>").Append(Encode($"{day.ToString("ddd", text.Culture)} {text.Number(day.Day)}, {TimesOn(text, item, day)}")).Append(' ').Append(Title(text, item)).Append(Place(job, item, ", ")).Append("</li>");
        }

        page.Append("</ul></div>");
    }

    private static void WriteDays(StringBuilder page, MailText text, PrintJob job, IReadOnlyList<DateOnly> days, CalendarItem[] items)
    {
        foreach (var day in days)
        {
            CalendarItem[] today = [.. items.Where(item => item.IsOn(day)).OrderByDescending(item => item.IsBar)];
            if (today.Length == 0)
            {
                continue;
            }

            page.Append("<h2>").Append(Encode(text.Date(day, "long"))).Append("</h2><table>");
            foreach (var item in today)
            {
                string?[] more =
                [
                    job.Options.ShowsPlaces ? item.Event.Location : null, item.Event is { HasAttendees: true, Organizer: { } organizer } ? organizer.Name ?? organizer.Address : null,
                    job.Calendars.Count > 1 ? job.Calendars.FirstOrDefault(calendar => calendar.Id == item.Event.CalendarId)?.Name : null
                ];
                page.Append("<tr><td>").Append(Encode(TimesOn(text, item, day))).Append("</td><td").Append(job.Options.IsColoured ? $" style=\"{ColourOf(job, item)}\"" : "").Append('>').Append(Title(text, item));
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

    private static string Title(MailText text, CalendarItem item) =>
        $"{(item.Event.Classification == "normal" ? "" : $"<svg class=\"lock\" viewBox=\"0 0 24 24\" role=\"img\" aria-label=\"{Encode(text["Calendar.Private"])}\"><path d=\"M6 11h12q1 0 1 1v8q0 1-1 1H6q-1 0-1-1v-8q0-1 1-1Zm2 0V7a4 4 0 0 1 8 0v4\"/></svg>")}"
        + $"<strong{(IsOff(item) ? " class=\"off\"" : "")}>{Encode(text.TitleOf(item.Event))}</strong>";

    private static string Place(PrintJob job, CalendarItem item, string before) => job.Options.ShowsPlaces && !string.IsNullOrWhiteSpace(item.Event.Location) ? Encode(before + item.Event.Location) : "";

    private static bool IsOff(CalendarItem item) => item.Event.Status == "cancelled" || item.Event.MyResponse == "declined";

    /// <summary>The line at its side, as on the screen: whole, dashed or dotted.</summary>
    private static string Look(CalendarItem item) =>
        IsOff(item) || item.Event.ShowAs == "free" ? "free" : item.Event.ShowAs == "tentative" || item.Event.MyResponse is "needsAction" or "tentative" ? "tentative" : "busy";

    private static string ColourOf(PrintJob job, CalendarItem item) =>
        job.Options.IsColoured ? Swatch.Style(job.Calendars.FirstOrDefault(calendar => calendar.Id == item.Event.CalendarId)?.Color ?? "#69797e") : "";

    /// <summary>Of an event over several days only what belongs to this one.</summary>
    private static string TimesOn(MailText text, CalendarItem item, DateOnly day) => (item.Event.IsAllDay, item.FirstDay == day, item.LastDay == day) switch
    {
        (true, _, _) or (_, false, false) => text["Calendar.AllDayWord"],
        (_, true, true) => text.Hours(item.Start, item.End),
        (_, true, _) => $"{text.Time(item.Start)} –",
        _ => $"– {text.Time(item.End)}"
    };

    private static string Columns(int days, int gutter) => Invariant($"--days:{days};--gutter:{gutter}mm;");

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Invariant(FormattableString value) => FormattableString.Invariant(value);

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}

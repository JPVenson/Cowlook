using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Calendars;

internal sealed class CalendarFileWriter : ICalendarFileWriter
{
    public async Task<int> WriteAsync(Stream target, string name, IAsyncEnumerable<string> objects, Func<string, Task>? leaveOut, CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(target, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true) { NewLine = "\r\n" };
        foreach (var line in new[] { ContentLine.Create("BEGIN", "VCALENDAR"), ContentLine.Create("VERSION", "2.0"), ContentLine.Create("PRODID", CalendarObject.ProductId), ContentLine.CreateText("X-WR-CALNAME", name) })
        {
            await writer.WriteLineAsync(line.Raw.AsMemory(), cancellationToken);
        }

        // Every object has the definitions of its zones with it. One of each is enough, in front of the first entry that uses it.
        var zones = new HashSet<string>(StringComparer.Ordinal);
        var count = 0;
        await foreach (var raw in objects.WithCancellation(cancellationToken))
        {
            var parts = ContentDocument.Read(raw, ParseLimits.Stored, out _)?.Root.Components.Where(component => component.Name == "VCALENDAR").SelectMany(calendar => calendar.Components).ToList() ?? [];
            if (!parts.Exists(part => part.Name != "VTIMEZONE"))
            {
                await (leaveOut?.Invoke(raw) ?? Task.CompletedTask);
                continue;
            }

            count++;
            foreach (var part in parts.Where(part => part.Name != "VTIMEZONE" || (part.Find("TZID")?.Value is { } zone && zones.Add(zone))))
            {
                await writer.WriteAsync(ContentDocument.Create(part).Write().AsMemory(), cancellationToken);
            }
        }

        await writer.WriteLineAsync("END:VCALENDAR".AsMemory(), cancellationToken);
        return count;
    }
}

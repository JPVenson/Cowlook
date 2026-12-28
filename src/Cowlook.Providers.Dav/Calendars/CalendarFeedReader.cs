using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Calendars;

/// <remarks>Tasks are left out: a list of tasks that nobody can tick off is of no use.</remarks>
internal sealed class CalendarFeedReader : ICalendarFeedReader
{
    private const int MaxItems = 20_000;

    public CalendarFeed Read(ReadOnlySpan<byte> content)
    {
        var document = ContentDocument.Read(ContentText.Decode(content), ParseLimits.Feed, out var status);
        if (status == ParseStatus.TooLarge)
        {
            throw new ProviderException(ProviderErrorKind.LimitExceeded, "The calendar is too large.");
        }

        var calendars = document?.Root.Components.Where(component => component.Name == "VCALENDAR").ToList() ?? [];
        if (calendars.Count == 0)
        {
            throw new ProviderException(ProviderErrorKind.Rejected, "This is no calendar.");
        }

        var zones = calendars.SelectMany(calendar => calendar.Components).Where(component => component.Name == "VTIMEZONE")
            .Select(zone => (Id: zone.Find("TZID")?.Value, Zone: zone)).Where(entry => entry.Id is not null)
            .DistinctBy(entry => entry.Id).ToDictionary(entry => entry.Id!, entry => entry.Zone, StringComparer.Ordinal);
        var groups = calendars.SelectMany(calendar => calendar.Components).Where(component => component.Name == "VEVENT").GroupBy(UidOf, StringComparer.Ordinal).ToList();
        if (groups.Count > MaxItems)
        {
            throw new ProviderException(ProviderErrorKind.LimitExceeded, "The calendar has too many entries.");
        }

        string? Find(params ReadOnlySpan<string> names)
        {
            foreach (var name in names)
            {
                if (calendars.Select(calendar => calendar.Find(name)?.Text.Trim()).FirstOrDefault(text => !string.IsNullOrEmpty(text)) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        return new(Find("NAME", "X-WR-CALNAME"), CalendarValues.ReadColor(Find("X-APPLE-CALENDAR-COLOR", "COLOR")),
            [.. groups.Select(group => ToItem(group.Key, [.. group], zones)).Where(item => item.Raw.Length <= ParseLimits.Stored.MaxLength)]);
    }

    /// <summary>An entry needs a UID. Files without one exist, and then its content has to do.</summary>
    private static string UidOf(ContentComponent item) =>
        item.Find("UID")?.Text.Trim() is { Length: > 0 } uid ? uid : "cowlook-" + Hash([item]);

    private static CalendarFeedItem ToItem(string uid, IReadOnlyList<ContentComponent> items, Dictionary<string, ContentComponent> zones)
    {
        var calendar = new ContentComponent("VCALENDAR");
        calendar.Add(ContentLine.Create("VERSION", "2.0"));
        calendar.Add(ContentLine.Create("PRODID", CalendarObject.ProductId));

        // Every entry gets the definitions of the zones it uses, because it is stored alone.
        var used = items.SelectMany(LinesOf).Select(line => line.Parameter("TZID")).OfType<string>().Distinct(StringComparer.Ordinal)
            .Where(zones.ContainsKey).Select(id => zones[id]).ToList();
        used.ForEach(calendar.Add);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Find("UID")?.Text))
            {
                item.Set(ContentLine.CreateText("UID", uid));
            }

            Repair(item);
            calendar.Add(item);
        }

        return new(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(uid)))[..32], Hash([.. used, .. items]), ContentDocument.Create(calendar).Write());
    }

    /// <summary>Many programs write a comma as it is. Some servers take it for the end of the text and drop the rest.</summary>
    private static void Repair(ContentComponent item)
    {
        foreach (var name in (ReadOnlySpan<string>)["SUMMARY", "LOCATION", "DESCRIPTION"])
        {
            if (item.Find(name) is { } line && ContentLine.CreateText(name, line.Text, line.Parameters) is var repaired && repaired.Value != line.Value)
            {
                item.Set(repaired);
            }
        }
    }

    private static IEnumerable<ContentLine> LinesOf(ContentComponent component) => component.Lines.Concat(component.Components.SelectMany(LinesOf));

    /// <summary>Many servers write the present time into every entry of every answer.</summary>
    private static string Hash(IEnumerable<ContentComponent> components)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var component in components)
        {
            Append(component);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..32];

        void Append(ContentComponent component)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(component.Name + "\n"));
            foreach (var node in component.Nodes)
            {
                if (node is ContentComponent inner)
                {
                    Append(inner);
                }
                else if (node is ContentLine { Name: not "DTSTAMP" } line)
                {
                    hash.AppendData(Encoding.UTF8.GetBytes(line.Raw + "\n"));
                }
            }
        }
    }
}

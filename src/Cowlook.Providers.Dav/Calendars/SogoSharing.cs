using System.Text;
using System.Xml.Linq;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Protocol;
using Cowlook.Providers.Dav.Text;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>Shares calendars in the way of SOGo (architecture/09, 5.7). Phones and SOGo itself see the same.</summary>
/// <param name="readCalendar">Reads a collection of the homes given.</param>
internal sealed class SogoSharing(DavSession session, IReadOnlyList<XName> properties, Func<DavResource, DavHomes, RemoteCalendar?> readCalendar) : ICalendarSharing
{
    private const string Creator = "ObjectCreator";
    private const string Eraser = "ObjectEraser";

    private static readonly (ShareLevel Level, string Suffix)[] Levels =
        [(ShareLevel.Write, "Modifier"), (ShareLevel.Respond, "Responder"), (ShareLevel.Read, "Viewer"), (ShareLevel.Busy, "DAndTViewer")];

    private readonly SogoAcl _acl = new(session);

    public async Task<IReadOnlyList<CalendarGrant>> ListGrantsAsync(string calendarKey, CancellationToken cancellationToken) =>
    [
        .. (await _acl.ListAsync(await CheckAsync(calendarKey, cancellationToken), cancellationToken))
            .Select(entry => new CalendarGrant(entry.Person, entry.IsGroup, entry.Name, ReadRights(entry.Roles)))
    ];

    public async Task SetGrantAsync(string calendarKey, string? person, CalendarRights rights, CancellationToken cancellationToken) =>
        await _acl.SetAsync(await CheckAsync(calendarKey, cancellationToken), person, WriteRights(rights), cancellationToken);

    public async Task RemoveGrantAsync(string calendarKey, string person, CancellationToken cancellationToken) =>
        await _acl.RemoveAsync(await CheckAsync(calendarKey, cancellationToken), person, cancellationToken);

    public Task<string?> FindPersonAsync(string address, CancellationToken cancellationToken) => _acl.FindPersonAsync(address, cancellationToken);

    public async Task<IReadOnlyList<RemoteCalendar>> ListOfferedAsync(string owner, CancellationToken cancellationToken)
    {
        var home = _acl.HomeOf(owner) + "Calendar/";
        var homes = await session.GetHomesAsync(cancellationToken) with { CalendarHomes = [home] };
        var resources = (await session.FindPropertiesAsync(home, 1, properties, cancellationToken)).Resources;

        // What the colleague has from others is not theirs to offer.
        return [.. resources.Select(resource => readCalendar(resource, homes)).OfType<RemoteCalendar>()
            .Where(calendar => string.Equals(calendar.OwnerAddress, owner, StringComparison.OrdinalIgnoreCase)).DistinctBy(calendar => calendar.Key)];
    }

    public Task SubscribeAsync(string owner, string offeredKey, CancellationToken cancellationToken) =>
        _acl.SubscribeAsync(session.CheckCollection(offeredKey, [_acl.HomeOf(owner) + "Calendar/"]), cancellationToken);

    public async Task UnsubscribeAsync(string calendarKey, CancellationToken cancellationToken) =>
        await _acl.UnsubscribeAsync(await CheckAsync(calendarKey, cancellationToken), cancellationToken);

    /// <summary>A request for a meeting that is none: RFC 6638, section 5. SOGo takes it at the own default calendar.</summary>
    public async Task<IReadOnlyList<PersonBusyPeriods>> ListBusyAsync(IReadOnlyList<string> addresses, Interval window, CancellationToken cancellationToken)
    {
        if (addresses.FirstOrDefault(address => address.Any(char.IsControl)) is { } strange)
        {
            throw new ArgumentException($"\"{strange}\" is no address.", nameof(addresses));
        }

        var question = new StringBuilder();
        foreach (var line in new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//cowlook//EN", "METHOD:REQUEST", "BEGIN:VFREEBUSY", $"UID:{Guid.NewGuid():D}",
            $"DTSTAMP:{Print(window.Start)}", $"DTSTART:{Print(window.Start)}", $"DTEND:{Print(window.End)}", $"ORGANIZER:mailto:{session.Address}" }
            .Concat(addresses.Select(address => $"ATTENDEE:mailto:{address}")).Concat(["END:VFREEBUSY", "END:VCALENDAR"]))
        {
            question.Append(line).Append("\r\n");
        }

        var response = await session.SendAsync(new("POST", $"{_acl.HomeOf(session.Address)}Calendar/personal/")
        {
            Text = question.ToString(), ContentType = "text/calendar; charset=utf-8"
        }, cancellationToken);
        if (!response.IsSuccess)
        {
            throw DavErrors.From(response);
        }

        try
        {
            var answers = DavXml.Read(response.Body).Elements(DavNames.CalDav + "response").Select(answer => (
                Address: (answer.Element(DavNames.CalDav + "recipient")?.Value ?? "").Trim(), IsKnown: answer.Element(DavNames.CalDav + "request-status")?.Value.TrimStart().StartsWith("2.", StringComparison.Ordinal) == true,
                Text: answer.Element(DavNames.CalendarData)?.Value)).ToList();
            return [.. addresses.Select(address => answers.Find(answer => string.Equals(answer.Address, $"mailto:{address}", StringComparison.OrdinalIgnoreCase)) is { IsKnown: true, Text: { } text }
                ? ReadBusy(address, text) : new(address, null, []))];
        }
        catch (FormatException exception)
        {
            throw new ProviderException(ProviderErrorKind.ProtocolViolation, exception.Message, innerException: exception);
        }

        static string Print(Instant instant) => InstantPattern.CreateWithInvariantCulture("uuuuMMdd'T'HHmmss'Z'").Format(instant);
    }

    internal static PersonBusyPeriods ReadBusy(string address, string text)
    {
        var (periods, days) = (new List<Interval>(), new List<LocalDate>());
        var lines = ContentDocument.Read(text, ParseLimits.Mail, out _)?.Root.Components.SelectMany(calendar => calendar.Components).Where(component => component.Name == "VFREEBUSY")
            .SelectMany(component => component.FindAll("FREEBUSY")) ?? throw new FormatException("The busy times cannot be read.");
        foreach (var part in lines.Where(line => !string.Equals(line.Parameter("FBTYPE"), "FREE", StringComparison.OrdinalIgnoreCase)).SelectMany(line => line.Value.Split(',')))
        {
            var ends = part.Split('/');
            if (ends.Length != 2 || CalendarValues.ReadInstant(ends[0].Trim()) is not { } start
                || (ends[1].StartsWith('P') ? start + CalendarValues.ReadDuration(ends[1].Trim()) : CalendarValues.ReadInstant(ends[1].Trim())) is not { } end || end <= start)
            {
                continue;
            }

            // SOGo writes a whole day as one from midnight to a second before midnight, wherever the person is.
            if (start.InUtc().TimeOfDay == LocalTime.Midnight && end.InUtc().TimeOfDay == new LocalTime(23, 59, 59))
            {
                var last = end.InUtc().Date;
                for (var day = start.InUtc().Date; day <= last && days.Count < 1000; day = day.PlusDays(1))
                {
                    days.Add(day);
                }
            }
            else
            {
                periods.Add(new(start, end));
            }
        }

        return new(address, periods, days);
    }

    private static CalendarRights ReadRights(IReadOnlySet<string> roles)
    {
        return new(LevelOf("Public"), LevelOf("Private"), LevelOf("Confidential"), roles.Contains(Creator), roles.Contains(Eraser));

        ShareLevel LevelOf(string entries) => Levels.FirstOrDefault(level => roles.Contains(entries + level.Suffix)).Level;
    }

    private static IEnumerable<string> WriteRights(CalendarRights rights) =>
        new[] { ("Public", rights.Normal), ("Private", rights.Private), ("Confidential", rights.Confidential) }
            .SelectMany(entry => Levels.Where(level => level.Level == entry.Item2).Select(level => entry.Item1 + level.Suffix))
            .Concat(rights.CanCreate ? [Creator] : []).Concat(rights.CanDelete ? [Eraser] : []);

    private async Task<string> CheckAsync(string calendarKey, CancellationToken cancellationToken) =>
        session.CheckCollection(calendarKey, (await session.GetHomesAsync(cancellationToken)).CalendarHomes);
}

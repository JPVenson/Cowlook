using System.Net;
using System.Xml.Linq;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Protocol;
using Cowlook.Providers.Dav.Text;
using NodaTime;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>CalDAV (RFC 4791).</summary>
internal sealed class CalendarProvider(DavSession session, DavOptions options, CalendarObjectParser parser)
    : CollectionProvider(session, options), ICalendarProvider
{
    private static readonly XName[] CollectionProperties =
    [
        DavNames.ResourceType, DavNames.DisplayName, DavNames.Owner, DavNames.Privileges, DavNames.CollectionTag, DavNames.SyncToken,
        DavNames.CalendarColor, DavNames.CalendarDescription, DavNames.Components, DavNames.MaxCalendarSize, DavNames.Transparency
    ];

    protected override PayloadFormat Format => PayloadFormat.ICalendar;

    protected override string Extension => ".ics";

    protected override string ContentType => "text/calendar; charset=utf-8";

    protected override (XName Report, XName Data) Multiget => (DavNames.CalDav + "calendar-multiget", DavNames.CalendarData);

    public ICalendarSharing? Sharing => Session.Profile.HasSogoSharing ? new SogoSharing(Session, CollectionProperties, ReadCalendar) : null;

    public async Task<CalendarBackEndInfo> GetInfoAsync(CancellationToken cancellationToken)
    {
        var homes = await Session.GetHomesAsync(cancellationToken);
        var (sendsMail, canCreate) = (Session.Profile.SendsMeetingMail, true);
        if (!Session.Profile.HasFixedLayout)
        {
            var answer = homes.CalendarHomes.Count == 0
                ? null
                : await Session.SendAsync(new("OPTIONS", homes.CalendarHomes[0]), cancellationToken);
            sendsMail = answer?.Compliance.Contains("calendar-auto-schedule", StringComparer.OrdinalIgnoreCase) == true;
            canCreate = answer?.Methods.Contains("MKCALENDAR", StringComparer.OrdinalIgnoreCase) == true;
        }

        var mode = sendsMail ? SchedulingMode.Server : SchedulingMode.None;

        // SOGo replaces every other address of the user by this one (D-26).
        return new(new(mode, mode), InboundScheduling.Cowlook, Session.Profile.HasFixedLayout ? [Session.Address] : homes.UserAddresses,
            homes.UserAddresses, canCreate);
    }

    public async Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken cancellationToken)
    {
        var homes = await Session.GetHomesAsync(cancellationToken);
        var calendars = new List<RemoteCalendar>();
        foreach (var home in homes.CalendarHomes)
        {
            var resources = await Session.ListCollectionsAsync(home, CollectionProperties, cancellationToken);
            calendars.AddRange(resources.Select(resource => ReadCalendar(resource, homes)).OfType<RemoteCalendar>());
        }

        return [.. calendars.DistinctBy(calendar => calendar.Key)];
    }

    public async Task<RemoteCalendar> CreateCalendarAsync(NewCalendar calendar, CancellationToken cancellationToken)
    {
        var homes = await Session.GetHomesAsync(cancellationToken);
        if (homes.CalendarHomes.Count == 0)
        {
            throw new ProviderException(ProviderErrorKind.NotSupported, "The account has no calendars.");
        }

        var path = homes.CalendarHomes[0] + calendar.Id.ToString("D") + "/";
        var components = new[] { (CalendarContents.Events, "VEVENT"), (CalendarContents.Tasks, "VTODO") }
            .Where(item => calendar.Contents.HasFlag(item.Item1))
            .Select(item => new XElement(DavNames.CalDav + "comp", new XAttribute("name", item.Item2)));
        var response = await Session.SendAsync(new("MKCALENDAR", path)
        {
            Xml = new(DavNames.CalDav + "mkcalendar", new XElement(DavNames.Dav + "set", new XElement(DavNames.Dav + "prop",
                WriteProperties(new(calendar.Name, calendar.Color)), new XElement(DavNames.Components, components))))
        }, cancellationToken);

        // A repeated request finds what the first one made. RFC 4791 names 403 for that, SOGo sends 405 and Radicale 409.
        var existing = response.IsSuccess || response.Status is HttpStatusCode.MethodNotAllowed or HttpStatusCode.Conflict or HttpStatusCode.Forbidden
            ? await FindCalendarAsync(path, homes, cancellationToken)
            : null;
        if (existing is null)
        {
            throw response.IsSuccess
                ? new ProviderException(ProviderErrorKind.ProtocolViolation, "The new calendar cannot be found.")
                : DavErrors.From(response);
        }

        // Some servers ignore the properties of the request.
        return response.IsSuccess && (existing.Name != calendar.Name || (calendar.Color is not null && !HaveSameColor(existing.Color, calendar.Color)))
            ? await UpdateCalendarAsync(path, new(calendar.Name, calendar.Color), cancellationToken)
            : existing;
    }

    public async Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken cancellationToken)
    {
        var path = await CheckCollectionAsync(calendarKey, cancellationToken);
        var properties = WriteProperties(patch).ToList();
        if (properties.Count != 0)
        {
            var answer = await Session.QueryAsync(new("PROPPATCH", path)
            {
                Xml = new(DavNames.Dav + "propertyupdate", new XElement(DavNames.Dav + "set", new XElement(DavNames.Dav + "prop", properties)))
            }, cancellationToken);
            var accepted = answer.Resources.SelectMany(resource => resource.Properties.Keys).ToHashSet();
            if (properties.Exists(property => !accepted.Contains(property.Name)))
            {
                throw new ProviderException(ProviderErrorKind.Rejected, "The server does not store this property.");
            }
        }

        return await FindCalendarAsync(path, await Session.GetHomesAsync(cancellationToken), cancellationToken)
            ?? throw new ProviderException(ProviderErrorKind.NotFound);
    }

    public async Task DeleteCalendarAsync(string calendarKey, CancellationToken cancellationToken)
    {
        var path = await CheckCollectionAsync(calendarKey, cancellationToken);
        var response = await Session.SendAsync(new("DELETE", path), cancellationToken);
        if (!response.IsSuccess && !response.IsMissing)
        {
            throw DavErrors.From(response);
        }
    }

    public async Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(
        string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken)
    {
        var path = await CheckCollectionAsync(calendarKey, cancellationToken);
        var objects = new List<RemoteObject>();
        foreach (var (content, component) in new[] { (CalendarContents.Events, "VEVENT"), (CalendarContents.Tasks, "VTODO") })
        {
            if (contents.HasFlag(content))
            {
                var range = new XElement(DavNames.CalDav + "time-range", new XAttribute("start", CalendarValues.FormatInstant(window.Start)),
                    new XAttribute("end", CalendarValues.FormatInstant(window.End)));
                objects.AddRange(ReadObjects(await QueryAsync(path, component, range, cancellationToken)));
            }
        }

        return objects;
    }

    protected override async Task<IReadOnlyList<string>> GetHomesAsync(CancellationToken cancellationToken) =>
        (await Session.GetHomesAsync(cancellationToken)).CalendarHomes;

    protected override void CheckContent(string raw)
    {
        CheckSize(raw);
        var content = parser.Parse(raw, ParseLimits.Stored);
        var problem = content switch
        {
            { Status: not ParseStatus.Ok } or { Items.Count: 0 } => "The calendar object is damaged.",
            { Method: not null } => "The calendar object is a scheduling message.",
            _ when content.Marks.HasFlag(CalendarObjectMarks.HasSeveralUids) => "The calendar object has more than one UID.",
            _ when !Session.Profile.KeepsFloatingTimes && HasFloatingTime(content) =>
                "The server would store the floating time as UTC.",
            _ => null
        };
        if (problem is not null)
        {
            throw new ProviderException(ProviderErrorKind.Rejected, problem);
        }
    }

    protected override string? ReadUid(string raw) => parser.Parse(raw, ParseLimits.Stored).Uid;

    protected override async Task<RemoteObject?> FindByUidAsync(string collection, string raw, CancellationToken cancellationToken)
    {
        var item = parser.Parse(raw, ParseLimits.Stored).Items[0];
        var filter = new XElement(DavNames.CalDav + "prop-filter", new XAttribute("name", "UID"),
            new XElement(DavNames.CalDav + "text-match", new XAttribute("collation", "i;octet"), item.Uid));
        var answer = await QueryAsync(collection, item is CalendarTask ? "VTODO" : "VEVENT", filter, cancellationToken);

        // The match is a part of the text, so the UID is compared again.
        return ReadObjects(answer).FirstOrDefault(found => ReadUid(found.Raw) == item.Uid);
    }

    private static bool HasFloatingTime(ParsedCalendarObject content) => content.Items.Any(item =>
        item.AnchorStart?.Kind == TimeKind.Floating || item.AnchorEnd?.Kind == TimeKind.Floating || item.RecurrenceId?.Kind == TimeKind.Floating);

    /// <summary>A query needs the component. SOGo finds nothing without it.</summary>
    private Task<DavMultistatus> QueryAsync(string path, string component, XElement filter, CancellationToken cancellationToken) =>
        Session.QueryAsync(new("REPORT", path)
        {
            Depth = 1,
            Xml = new(DavNames.CalDav + "calendar-query",
                new XElement(DavNames.Dav + "prop", new XElement(DavNames.ETag), new XElement(DavNames.CalendarData)),
                new XElement(DavNames.CalDav + "filter", new XElement(DavNames.CalDav + "comp-filter", new XAttribute("name", "VCALENDAR"),
                    new XElement(DavNames.CalDav + "comp-filter", new XAttribute("name", component), filter))))
        }, cancellationToken);

    private async Task<RemoteCalendar?> FindCalendarAsync(string path, DavHomes homes, CancellationToken cancellationToken)
    {
        var response = await Session.SendAsync(new("PROPFIND", path)
        {
            Depth = 0,
            Xml = new(DavNames.Dav + "propfind", new XElement(DavNames.Dav + "prop", CollectionProperties.Select(name => new XElement(name))))
        }, cancellationToken);
        return response.IsMissing ? null
            : Session.ReadMultistatus(response).Resources.Select(resource => ReadCalendar(resource, homes)).OfType<RemoteCalendar>().FirstOrDefault();
    }

    /// <returns>Null for what is no calendar, or takes neither events nor tasks.</returns>
    private RemoteCalendar? ReadCalendar(DavResource resource, DavHomes homes)
    {
        var path = DavPath.AsCollection(resource.Path);
        if (!resource.HasChild(DavNames.ResourceType, DavNames.Calendar) || !homes.CalendarHomes.Contains(DavPath.Parent(path)))
        {
            return null;
        }

        var components = resource.Properties.TryGetValue(DavNames.Components, out var element)
            ? element.Elements(DavNames.CalDav + "comp").Select(item => item.Attribute("name")?.Value.ToUpperInvariant()).ToHashSet()
            : null;
        var contents = (components?.Contains("VEVENT") ?? true ? CalendarContents.Events : 0)
            | (components?.Contains("VTODO") ?? true ? CalendarContents.Tasks : 0);
        if (contents == CalendarContents.None)
        {
            return null;
        }

        var owner = resource.Hrefs(DavNames.Owner).Select(href => DavPath.Normalize(href, Session.BaseUrl)).OfType<string>()
            .Select(DavPath.AsCollection).FirstOrDefault();
        var isMine = owner is null || homes.Principal is null || owner == homes.Principal;
        var access = FindAccess(resource, isMine);
        var kind = resource.HasChild(DavNames.ResourceType, DavNames.CalendarServer + "subscribed") ? CalendarKind.Subscription
            : isMine ? CalendarKind.Own : CalendarKind.SharedWithMe;
        var ownerName = owner is null ? null : DavPath.Name(owner);
        return new(path, SogoAcl.WithoutOwner(resource.Text(DavNames.DisplayName), isMine ? null : ownerName) ?? DavPath.Name(path), resource.Text(DavNames.CalendarDescription),
            CalendarValues.ReadColor(resource.Text(DavNames.CalendarColor)),
            isMine ? Session.Address : ownerName?.Contains('@', StringComparison.Ordinal) == true ? ownerName : null,
            access, kind, contents, FindCapabilities(access, kind, path) | FindBusyChoice(resource, access),
            new(int.MaxValue, int.TryParse(resource.Text(DavNames.MaxCalendarSize), out var size) && size > 0 ? size : null, null), ReadTag(resource));
    }

    private static CalendarAccess FindAccess(DavResource resource, bool isMine)
    {
        if (!resource.Properties.TryGetValue(DavNames.Privileges, out var element))
        {
            return isMine ? CalendarAccess.Owner : CalendarAccess.ReadOnly;
        }

        // "all" alone does not count: SOGo names it for its read-only directory too.
        var privileges = element.Elements(DavNames.Dav + "privilege").Elements().Select(item => item.Name.LocalName).ToHashSet();
        var canWrite = privileges.Contains("write") || privileges.Contains("write-content") || privileges.Contains("bind");
        return canWrite ? (isMine ? CalendarAccess.Owner : CalendarAccess.ReadWrite)
            : privileges.Contains("read") ? CalendarAccess.ReadOnly
            : CalendarAccess.FreeBusyOnly;
    }

    private static CalendarCapabilities FindBusyChoice(DavResource resource, CalendarAccess access) =>
        access != CalendarAccess.Owner || !resource.Properties.TryGetValue(DavNames.Transparency, out var choice) || !choice.HasElements ? CalendarCapabilities.None
            : CalendarCapabilities.BusyChoice | (choice.Element(DavNames.CalDav + "transparent") is null ? CalendarCapabilities.None : CalendarCapabilities.LeftOutOfBusy);

    private CalendarCapabilities FindCapabilities(CalendarAccess access, CalendarKind kind, string path)
    {
        var sharing = !Session.Profile.HasSogoSharing ? CalendarCapabilities.None
            : access == CalendarAccess.Owner ? CalendarCapabilities.Sharing : kind == CalendarKind.SharedWithMe ? CalendarCapabilities.Unsubscribe : CalendarCapabilities.None;
        if (access is CalendarAccess.ReadOnly or CalendarAccess.FreeBusyOnly || kind == CalendarKind.Subscription)
        {
            return sharing;
        }

        var result = sharing | CalendarCapabilities.WriteEvents | CalendarCapabilities.ServerColor | CalendarCapabilities.FreeFormRecurrence
            | CalendarCapabilities.ExtraDates | CalendarCapabilities.Classification | CalendarCapabilities.Attachments;
        if (Session.Profile.KeepsFloatingTimes)
        {
            result |= CalendarCapabilities.FloatingTimes;
        }

        if (access == CalendarAccess.Owner)
        {
            // The calendar "personal" of SOGo cannot be deleted, and invitations arrive in it.
            result |= Session.Profile.HasFixedLayout && DavPath.Name(path) == "personal" ? 0 : CalendarCapabilities.ManageCalendar;
            result |= Session.Profile.SendsMeetingMail ? CalendarCapabilities.Attendees : 0;

            // mailcow lets SOGo look every minute for mails that are due.
            result |= Session.Profile.HasSogoSharing ? CalendarCapabilities.EmailReminders : 0;
        }

        return result;
    }

    private IEnumerable<XElement> WriteProperties(CalendarPatch patch)
    {
        if (patch.Name is { } name)
        {
            yield return new(DavNames.DisplayName, name);
        }

        if (patch.Color is { } color)
        {
            if (!HaveSameColor(CalendarValues.ReadColor(color), color))
            {
                throw new ArgumentException("A colour has the form #RRGGBB.", nameof(patch));
            }

            yield return new(DavNames.CalendarColor, Session.Profile.HasColorsWithAlpha ? color + "FF" : color);
        }

        if (patch.MakesBusy is { } makesBusy)
        {
            yield return new(DavNames.Transparency, new XElement(DavNames.CalDav + (makesBusy ? "opaque" : "transparent")));
        }
    }

    private static bool HaveSameColor(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

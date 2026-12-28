using System.Xml.Linq;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Protocol;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>
/// Shares calendars in the way of SOGo (architecture/09, 5.7): the owner sends <c>acl-query</c> documents to the calendar, and a
/// colleague posts <c>subscribe</c> to it. Phones and SOGo itself see the same.
/// </summary>
/// <param name="readCalendar">Reads a collection of the homes given.</param>
internal sealed class SogoSharing(DavSession session, IReadOnlyList<XName> properties, Func<DavResource, DavHomes, RemoteCalendar?> readCalendar) : ICalendarSharing
{
    /// <summary>What SOGo calls everybody who has no entry of their own.</summary>
    private const string Everybody = "<default>";
    private const string Creator = "ObjectCreator";
    private const string Eraser = "ObjectEraser";

    private static readonly (ShareLevel Level, string Suffix)[] Levels =
        [(ShareLevel.Write, "Modifier"), (ShareLevel.Respond, "Responder"), (ShareLevel.Read, "Viewer"), (ShareLevel.Busy, "DAndTViewer")];

    public async Task<IReadOnlyList<CalendarGrant>> ListGrantsAsync(string calendarKey, CancellationToken cancellationToken)
    {
        var path = await CheckAsync(calendarKey, cancellationToken);
        var people = (await AskAsync(path, new(DavNames.Inverse + "user-list"), cancellationToken))?.Elements().Where(element => element.Name.LocalName == "user")
            .Select(user => (Id: Child(user, "id") ?? "", Name: Child(user, "displayName"))).Where(user => user.Id.Length != 0) ?? [];
        return await Task.WhenAll(people.Prepend((Id: Everybody, Name: null)).Select(async person =>
        {
            var roles = await AskAsync(path, new(DavNames.Inverse + "roles", new XAttribute("user", person.Id)), cancellationToken);
            var isGroup = person.Id.StartsWith('@');
            return new CalendarGrant(person.Id == Everybody ? null : isGroup ? person.Id[1..] : person.Id, isGroup, person.Name == person.Id ? null : person.Name,
                ReadRights(roles?.Elements().Select(role => role.Name.LocalName).ToHashSet() ?? []));
        }));
    }

    public async Task SetGrantAsync(string calendarKey, string? person, CalendarRights rights, CancellationToken cancellationToken) =>
        await AskAsync(await CheckAsync(calendarKey, cancellationToken), new(DavNames.Inverse + "set-roles", new XAttribute("user", person ?? Everybody),
            WriteRights(rights).Select(role => new XElement(DavNames.Inverse + role))), cancellationToken);

    public async Task RemoveGrantAsync(string calendarKey, string person, CancellationToken cancellationToken) =>
        await AskAsync(await CheckAsync(calendarKey, cancellationToken), new(DavNames.Inverse + "remove-user", new XAttribute("user", person)), cancellationToken);

    /// <summary>For somebody it does not know SOGo answers with its public user.</summary>
    public async Task<string?> FindPersonAsync(string address, CancellationToken cancellationToken)
    {
        var resources = (await session.FindPropertiesAsync(PrincipalOf(address), 0, [DavNames.DisplayName], cancellationToken)).Resources;
        return resources is [var resource, ..] && string.Equals(DavPath.Name(resource.Path), address, StringComparison.OrdinalIgnoreCase)
            ? resource.Text(DavNames.DisplayName) is { Length: > 0 } name ? name : address : null;
    }

    public async Task<IReadOnlyList<RemoteCalendar>> ListOfferedAsync(string owner, CancellationToken cancellationToken)
    {
        var home = PrincipalOf(owner) + "Calendar/";
        var homes = await session.GetHomesAsync(cancellationToken) with { CalendarHomes = [home] };
        var resources = (await session.FindPropertiesAsync(home, 1, properties, cancellationToken)).Resources;

        // What the colleague has from others is not theirs to offer.
        return [.. resources.Select(resource => readCalendar(resource, homes)).OfType<RemoteCalendar>()
            .Where(calendar => string.Equals(calendar.OwnerAddress, owner, StringComparison.OrdinalIgnoreCase)).DistinctBy(calendar => calendar.Key)];
    }

    public Task SubscribeAsync(string owner, string offeredKey, CancellationToken cancellationToken) =>
        PostAsync(session.CheckCollection(offeredKey, [PrincipalOf(owner) + "Calendar/"]), "subscribe", cancellationToken);

    public async Task UnsubscribeAsync(string calendarKey, CancellationToken cancellationToken) =>
        await PostAsync(await CheckAsync(calendarKey, cancellationToken), "unsubscribe", cancellationToken);

    private static string? Child(XElement element, string name) => element.Elements().FirstOrDefault(child => child.Name.LocalName == name)?.Value.Trim();

    private static CalendarRights ReadRights(HashSet<string> roles)
    {
        return new(LevelOf("Public"), LevelOf("Private"), LevelOf("Confidential"), roles.Contains(Creator), roles.Contains(Eraser));

        ShareLevel LevelOf(string entries) => Levels.FirstOrDefault(level => roles.Contains(entries + level.Suffix)).Level;
    }

    private static IEnumerable<string> WriteRights(CalendarRights rights) =>
        new[] { ("Public", rights.Normal), ("Private", rights.Private), ("Confidential", rights.Confidential) }
            .SelectMany(entry => Levels.Where(level => level.Level == entry.Item2).Select(level => entry.Item1 + level.Suffix))
            .Concat(rights.CanCreate ? [Creator] : []).Concat(rights.CanDelete ? [Eraser] : []);

    private string PrincipalOf(string address) => DavPath.Normalize(session.BaseUrl.AbsolutePath, session.BaseUrl) + DavPath.Encode(address) + "/";

    private async Task<string> CheckAsync(string calendarKey, CancellationToken cancellationToken) =>
        session.CheckCollection(calendarKey, (await session.GetHomesAsync(cancellationToken)).CalendarHomes);

    /// <returns>The answer, or null if there is none because something was changed.</returns>
    private async Task<XElement?> AskAsync(string path, XElement question, CancellationToken cancellationToken)
    {
        var response = await session.SendAsync(new("REPORT", path) { Depth = 0, Xml = new(DavNames.Inverse + "acl-query", question) }, cancellationToken);
        if (!response.IsSuccess)
        {
            throw DavErrors.From(response);
        }

        try
        {
            return response.Body.Length == 0 ? null : DavXml.Read(response.Body);
        }
        catch (FormatException exception)
        {
            throw new ProviderException(ProviderErrorKind.ProtocolViolation, exception.Message, innerException: exception);
        }
    }

    private async Task PostAsync(string path, string name, CancellationToken cancellationToken)
    {
        var response = await session.SendAsync(new("POST", path) { Xml = new(DavNames.Inverse + name) }, cancellationToken);
        if (!response.IsSuccess)
        {
            throw DavErrors.From(response);
        }
    }
}

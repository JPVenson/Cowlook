using System.Xml.Linq;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>
/// Who may use a collection of SOGo, whatever is in it (architecture/09, 5.7): the owner sends <c>acl-query</c> documents to it, and a
/// colleague posts <c>subscribe</c>. What the roles mean depends on what is in the collection.
/// </summary>
internal sealed class SogoAcl(DavSession session)
{
    /// <summary>What SOGo calls everybody who has no entry of their own.</summary>
    private const string Everybody = "<default>";

    /// <param name="Person">Null for everybody else.</param>
    public sealed record Entry(string? Person, bool IsGroup, string? Name, IReadOnlySet<string> Roles);

    public string HomeOf(string address) => DavPath.Normalize(session.BaseUrl.AbsolutePath, session.BaseUrl) + DavPath.Encode(address) + "/";

    public async Task<IReadOnlyList<Entry>> ListAsync(string path, CancellationToken cancellationToken)
    {
        var people = (await AskAsync(path, new(DavNames.Inverse + "user-list"), cancellationToken))?.Elements().Where(element => element.Name.LocalName == "user")
            .Select(user => (Id: Child(user, "id") ?? "", Name: Child(user, "displayName"))).Where(user => user.Id.Length != 0) ?? [];
        return await Task.WhenAll(people.Prepend((Id: Everybody, Name: null)).Select(async person =>
        {
            var roles = await AskAsync(path, new(DavNames.Inverse + "roles", new XAttribute("user", person.Id)), cancellationToken);
            var isGroup = person.Id.StartsWith('@');
            return new Entry(person.Id == Everybody ? null : isGroup ? person.Id[1..] : person.Id, isGroup, person.Name == person.Id ? null : person.Name,
                roles?.Elements().Select(role => role.Name.LocalName).ToHashSet() ?? []);
        }));
    }

    public Task SetAsync(string path, string? person, IEnumerable<string> roles, CancellationToken cancellationToken) => AskAsync(path,
        new(DavNames.Inverse + "set-roles", new XAttribute("user", person ?? Everybody), roles.Select(role => new XElement(DavNames.Inverse + role))), cancellationToken);

    public Task RemoveAsync(string path, string person, CancellationToken cancellationToken) =>
        AskAsync(path, new(DavNames.Inverse + "remove-user", new XAttribute("user", person)), cancellationToken);

    /// <summary>For somebody it does not know SOGo answers with its public user.</summary>
    public async Task<string?> FindPersonAsync(string address, CancellationToken cancellationToken)
    {
        var resources = (await session.FindPropertiesAsync(HomeOf(address), 0, [DavNames.DisplayName], cancellationToken)).Resources;
        return resources is [var resource, ..] && string.Equals(DavPath.Name(resource.Path), address, StringComparison.OrdinalIgnoreCase)
            ? resource.Text(DavNames.DisplayName) is { Length: > 0 } name ? name : address : null;
    }

    public Task SubscribeAsync(string path, CancellationToken cancellationToken) => PostAsync(path, "subscribe", cancellationToken);

    public Task UnsubscribeAsync(string path, CancellationToken cancellationToken) => PostAsync(path, "unsubscribe", cancellationToken);

    /// <summary>SOGo writes the owner behind the name, "Work (Ada &lt;ada@example.org&gt;)", and the owner is known anyway.</summary>
    public static string? WithoutOwner(string? text, string? owner) =>
        text is not null && owner is not null && text.EndsWith($"<{owner}>)", StringComparison.OrdinalIgnoreCase) && text.LastIndexOf(" (", StringComparison.Ordinal) is > 0 and var start
            ? text[..start] : text;

    private static string? Child(XElement element, string name) => element.Elements().FirstOrDefault(child => child.Name.LocalName == name)?.Value.Trim();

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

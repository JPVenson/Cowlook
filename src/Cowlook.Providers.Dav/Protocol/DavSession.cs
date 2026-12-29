using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Calendars;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>The requests of one account: its credential, its addresses and the check that a key belongs to it.</summary>
internal sealed class DavSession(DavClient client, DavProfile profile, GroupwareAccount account, ITraceWriter? trace = null)
{
    // mailcow counts refused sign-ins towards a ban, so a refused secret is remembered. Only its hash is kept.
    private byte[]? _refused;
    private DavHomes? _homes;

    public DavProfile Profile => profile;

    public string Address => account.Address;

    public Uri BaseUrl => client.BaseUrl;

    /// <summary>Sends a request. If the connection is lost, one that only reads is sent once more.</summary>
    /// <exception cref="ProviderException">No answer, or the credential was refused.</exception>
    public async Task<DavResponse> SendAsync(DavRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await SendOnceAsync(request, cancellationToken);
        }
        catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.ConnectionLost
            && request.Method is ("PROPFIND" or "REPORT" or "GET" or "OPTIONS"))
        {
            return await SendOnceAsync(request, cancellationToken);
        }
    }

    /// <summary>Sends a request whose answer has to be a multistatus.</summary>
    public async Task<DavMultistatus> QueryAsync(DavRequest request, CancellationToken cancellationToken) =>
        ReadMultistatus(await SendAsync(request, cancellationToken));

    public DavMultistatus ReadMultistatus(DavResponse response)
    {
        if (response.Status != HttpStatusCode.MultiStatus)
        {
            throw response.IsSuccess
                ? new ProviderException(ProviderErrorKind.ProtocolViolation, $"HTTP {(int)response.Status} instead of 207")
                : DavErrors.From(response);
        }

        try
        {
            return DavMultistatus.Read(response.Body, response.Path, client.BaseUrl);
        }
        catch (FormatException exception)
        {
            throw new ProviderException(ProviderErrorKind.ProtocolViolation, exception.Message, innerException: exception);
        }
    }

    public Task<DavMultistatus> FindPropertiesAsync(string path, int depth, IEnumerable<XName> names, CancellationToken cancellationToken) =>
        QueryAsync(new("PROPFIND", path)
        {
            Depth = depth,
            Xml = new(DavNames.Dav + "propfind", new XElement(DavNames.Dav + "prop", names.Select(name => new XElement(name))))
        }, cancellationToken);

    public async Task<DavHomes> GetHomesAsync(CancellationToken cancellationToken) =>
        _homes ??= await (profile.HasFixedLayout ? ReadFixedHomesAsync(cancellationToken) : DiscoverAsync(cancellationToken));

    /// <summary>Reads the collections in a home. If the home is gone, the next call looks for it again.</summary>
    public async Task<IReadOnlyList<DavResource>> ListCollectionsAsync(string home, IEnumerable<XName> names, CancellationToken cancellationToken)
    {
        try
        {
            return (await FindPropertiesAsync(home, 1, names, cancellationToken)).Resources;
        }
        catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.NotFound)
        {
            _homes = null;
            throw;
        }
    }

    /// <summary>Refuses a collection that is not directly below a home of this account. Nothing is sent for it.</summary>
    public string CheckCollection(string key, IReadOnlyList<string> homes) =>
        key.EndsWith('/') && DavPath.Normalize(key, client.BaseUrl) == key && homes.Contains(DavPath.Parent(key), StringComparer.Ordinal)
            ? key
            : throw new ProviderException(ProviderErrorKind.NotFound, "The collection does not belong to this account.");

    /// <summary>Refuses a resource that is not directly in a collection of this account.</summary>
    public string CheckObject(string key, IReadOnlyList<string> homes)
    {
        if (key.EndsWith('/') || DavPath.Normalize(key, client.BaseUrl) != key)
        {
            throw new ProviderException(ProviderErrorKind.NotFound, "The resource does not belong to this account.");
        }

        CheckCollection(DavPath.Parent(key), homes);
        return key;
    }

    private async Task<DavResponse> SendOnceAsync(DavRequest request, CancellationToken cancellationToken)
    {
        var credential = await account.Credentials.GetAsync(cancellationToken);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{credential.LoginName}\0{credential.Password}"));
        if (_refused is { } refused && CryptographicOperations.FixedTimeEquals(refused, hash))
        {
            throw new ProviderException(ProviderErrorKind.AuthenticationFailed, "This credential was refused before and is not sent again.");
        }

        var response = await SendAsync(request, credential, cancellationToken);
        if (response.Status == HttpStatusCode.Unauthorized)
        {
            _refused = hash;
            await account.Credentials.ReportRejectedAsync(credential, CancellationToken.None);
            throw DavErrors.From(response);
        }

        return response;
    }

    /// <summary>What an entry contains is private, so the trace has addresses and lengths only.</summary>
    private async Task<DavResponse> SendAsync(DavRequest request, GroupwareCredential credential, CancellationToken cancellationToken)
    {
        if (trace is null)
        {
            return await client.SendAsync(request, credential, cancellationToken);
        }

        var question = request.Xml is { } xml ? $", {xml.Name.LocalName}" : request.Text is { } text ? $", {text.Length} characters" : "";
        trace.WriteClient($"{request.Method} {request.Path}{(request.Depth is { } depth ? $", depth {depth}" : "")}{question}{(request.IfMatch is { } version ? $", if it is {version}" : "")}");
        try
        {
            var response = await client.SendAsync(request, credential, cancellationToken);
            trace.WriteServer($"{(int)response.Status} for {request.Method} {response.Path}, {response.Body.Length} bytes{(response.ETag is { } tag ? $", version {tag}" : "")}");
            return response;
        }
        catch (ProviderException exception)
        {
            trace.WriteServer($"no answer to {request.Method} {request.Path}: {exception.Kind}");
            throw;
        }
    }

    private async Task<DavHomes> ReadFixedHomesAsync(CancellationToken cancellationToken)
    {
        var principal = DavPath.Normalize(client.BaseUrl.AbsolutePath, client.BaseUrl) + DavPath.Encode(account.UserName ?? account.Address) + "/";
        var answer = await FindPropertiesAsync(principal, 0, [DavNames.UserAddresses], cancellationToken);
        return new(principal, [principal + "Calendar/"], [principal + "Contacts/"], ReadAddresses(answer));
    }

    /// <summary>Asks the configured address for the principal and the principal for its homes (architecture/09, 4.3).</summary>
    private async Task<DavHomes> DiscoverAsync(CancellationToken cancellationToken)
    {
        XName[] names = [DavNames.CurrentPrincipal, DavNames.CalendarHome, DavNames.AddressBookHome, DavNames.UserAddresses, DavNames.ResourceType];
        var root = DavPath.Normalize(client.BaseUrl.AbsolutePath, client.BaseUrl)!;
        var answer = await TryFindAsync(root, names, cancellationToken)
            ?? await TryFindAsync("/.well-known/caldav", names, cancellationToken)
            ?? throw new ProviderException(ProviderErrorKind.NotFound, "There is no DAV service at the configured address.");
        var principal = ReadPaths(answer, DavNames.CurrentPrincipal).FirstOrDefault();
        if (principal is not null)
        {
            answer = await TryFindAsync(principal, names, cancellationToken) ?? answer;
        }

        var calendars = ReadPaths(answer, DavNames.CalendarHome);
        var books = ReadPaths(answer, DavNames.AddressBookHome);

        // Without a principal the configured address is taken for the home.
        return new(principal, calendars.Count == 0 && principal is null ? [root] : calendars,
            books.Count == 0 && principal is null ? [root] : books, ReadAddresses(answer))
        {
            CalendarHomeElsewhere = answer.Resources.SelectMany(resource => resource.Hrefs(DavNames.CalendarHome))
                .Select(href => Uri.TryCreate(href.Trim(), UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps && !DavPath.IsSameOrigin(address, client.BaseUrl) ? address : null)
                .FirstOrDefault(address => address is not null)
        };
    }

    private async Task<DavMultistatus?> TryFindAsync(string path, XName[] names, CancellationToken cancellationToken)
    {
        try
        {
            return await FindPropertiesAsync(path, 0, names, cancellationToken);
        }
        catch (ProviderException exception) when (exception.Kind is ProviderErrorKind.NotFound or ProviderErrorKind.NotSupported)
        {
            return null;
        }
    }

    private List<string> ReadPaths(DavMultistatus answer, XName property) =>
        [.. answer.Resources.SelectMany(resource => resource.Hrefs(property)).Select(href => DavPath.Normalize(href, client.BaseUrl))
            .OfType<string>().Select(DavPath.AsCollection).Distinct(StringComparer.Ordinal)];

    private List<string> ReadAddresses(DavMultistatus answer) =>
        [.. answer.Resources.SelectMany(resource => resource.Hrefs(DavNames.UserAddresses))
            .Where(href => href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)).Select(ItemReader.ReadAddress)
            .Prepend(account.Address).Distinct(StringComparer.OrdinalIgnoreCase)];
}

using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Contacts;
using Cowlook.Providers.Dav.Protocol;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Dav;

/// <summary>Has one client for each server, so that a slow one holds up nobody at the others.</summary>
internal sealed class GroupwareProviderFactory(
    IReadOnlyDictionary<string, DavOptions> servers, CalendarObjectParser parser, ILogger<DavClient> logger, IProtocolTrace? trace = null) : IGroupwareProviderFactory, IDisposable
{
    private readonly Dictionary<string, DavClient> _clients = servers.ToDictionary(server => server.Key, server => new DavClient(server.Value, logger), StringComparer.Ordinal);

    public IGroupwareProviders Open(string backEndId, GroupwareAccount account) => _clients.TryGetValue(backEndId, out var client)
        ? Open(client, servers[backEndId], parser, account, trace)
        : throw new ProviderException(ProviderErrorKind.NotSupported, "This server has no calendars and contacts.");

    public void Dispose()
    {
        foreach (var client in _clients.Values)
        {
            client.Dispose();
        }
    }

    internal static IGroupwareProviders Open(DavClient client, DavOptions options, CalendarObjectParser parser, GroupwareAccount account, IProtocolTrace? trace = null)
    {
        var session = new DavSession(client, DavProfile.For(options.Dialect), account, trace?.Open(account.Address, "dav"));
        return new Providers(new CalendarProvider(session, options, parser), new ContactsProvider(session, options));
    }

    private sealed record Providers(ICalendarProvider Calendars, IContactsProvider Contacts) : IGroupwareProviders;
}

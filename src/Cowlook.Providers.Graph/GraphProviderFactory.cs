using System.Net.Http;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Graph;

/// <param name="others">For every server that is not at Microsoft.</param>
/// <param name="servers">Addresses of Microsoft Graph by the id of the back end.</param>
internal sealed class GraphProviderFactory(
    IGroupwareProviderFactory others, IReadOnlyDictionary<string, Uri> servers, HttpClient http, ICalendarObjectParser parser, ITimeZoneCatalog zones, IProtocolTrace? trace) : IGroupwareProviderFactory, IDisposable
{
    public IGroupwareProviders Open(string backEndId, GroupwareAccount account) => servers.TryGetValue(backEndId, out var root)
        ? new Providers(new GraphCalendarProvider(new(http, root, account, trace?.Open(account.UserName ?? account.Address, "graph")), account.Address, parser, zones), WithoutContacts.Instance)
        : others.Open(backEndId, account);

    public void Dispose()
    {
        http.Dispose();
        (others as IDisposable)?.Dispose();
    }

    private sealed record Providers(ICalendarProvider Calendars, IContactsProvider Contacts) : IGroupwareProviders;
}

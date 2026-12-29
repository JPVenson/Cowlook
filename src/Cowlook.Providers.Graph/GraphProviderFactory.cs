using System.Net.Http;
using Cowlook.Core.Calendar;
using Cowlook.Core.Configuration;
using Cowlook.Core.Contacts;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Graph;

/// <param name="others">For every server that is not at Microsoft.</param>
/// <param name="servers">What is wanted from Microsoft Graph, by the id of the back end.</param>
internal sealed class GraphProviderFactory(IGroupwareProviderFactory others, IReadOnlyDictionary<string, GraphOptions> servers, HttpClient http, ICalendarObjectParser calendars, IContactCardParser cards,
    ITimeZoneCatalog zones, IProtocolTrace? trace) : IGroupwareProviderFactory, IDisposable
{
    public IGroupwareProviders Open(string backEndId, GroupwareAccount account)
    {
        if (!servers.TryGetValue(backEndId, out var wanted))
        {
            return others.Open(backEndId, account);
        }

        var client = new GraphClient(http, wanted.BaseUrl, account, trace?.Open(account.UserName ?? account.Address, "graph"));
        return new Providers(
            new MicrosoftCalendars(wanted.Calendars ? new(client, account.Address, calendars, zones) : null, wanted.Tasks ? new(client, account.Address, calendars, zones) : null),
            wanted.Contacts ? new GraphContactsProvider(client, cards) : WithoutContacts.Instance);
    }

    public void Dispose()
    {
        http.Dispose();
        (others as IDisposable)?.Dispose();
    }

    private sealed record Providers(ICalendarProvider Calendars, IContactsProvider Contacts) : IGroupwareProviders;
}

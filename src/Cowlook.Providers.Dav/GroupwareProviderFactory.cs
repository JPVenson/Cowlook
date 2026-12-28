using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Contacts;
using Cowlook.Providers.Dav.Protocol;

namespace Cowlook.Providers.Dav;

internal sealed class GroupwareProviderFactory(DavClient client, DavOptions options, CalendarObjectParser parser, IProtocolTrace? trace = null) : IGroupwareProviderFactory
{
    public IGroupwareProviders Open(GroupwareAccount account)
    {
        var session = new DavSession(client, DavProfile.For(options.Dialect), account, trace?.Open(account.Address, "dav"));
        return new Providers(new CalendarProvider(session, options, parser), new ContactsProvider(session, options));
    }

    private sealed record Providers(ICalendarProvider Calendars, IContactsProvider Contacts) : IGroupwareProviders;
}

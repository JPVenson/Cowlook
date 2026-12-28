using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>The providers of an account with <see cref="CombinedCalendarProvider"/> in place of its own calendars.</summary>
internal sealed record CombinedProviders(CombinedCalendarProvider Combined, IContactsProvider Contacts) : IGroupwareProviders, IDisposable
{
    public ICalendarProvider Calendars => Combined;

    public void Dispose() => Combined.Dispose();
}

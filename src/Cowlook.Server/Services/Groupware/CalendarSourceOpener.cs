using Cowlook.Core.Calendar;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Opens calendars that are not at the account's own server, whatever kind they are of.</summary>
internal sealed class CalendarSourceOpener(
    IExternalCalendarFactory servers, CalendarFeedClient feeds, ICalendarFeedReader reader, CalendarSourceProtector protector, IServiceScopeFactory scopes, ContactIndexer contacts, TimeProvider clock)
{
    /// <exception cref="ProviderException">The source cannot be reached or refuses the credential.</exception>
    public async Task<IExternalCalendars> OpenAsync(PrincipalScope owner, CalendarSourceKind kind, CalendarSourceAccess access, CancellationToken cancellationToken) => kind switch
    {
        CalendarSourceKind.Web => new WebCalendarProvider((version, token) => feeds.FetchAsync(access.Address, version, token), reader),
        CalendarSourceKind.Holidays => new WebCalendarProvider(new HolidayFeed(access.Region, access.Language, clock).FetchAsync, reader),
        CalendarSourceKind.Birthdays => new WebCalendarProvider(new BirthdayFeed(owner, access.Language, scopes, contacts).FetchAsync, reader),
        _ => await servers.OpenAsync(access.Address, new(access.UserName ?? "", access.Password ?? ""), cancellationToken)
    };

    /// <inheritdoc cref="OpenAsync(PrincipalScope, CalendarSourceKind, CalendarSourceAccess, CancellationToken)"/>
    public Task<IExternalCalendars> OpenAsync(CalendarSourceDto source, CancellationToken cancellationToken) => protector.TryUnprotect(source.ProtectedAccess) is { } access
        ? OpenAsync(new(source.Account.PrincipalId), source.Kind, access, cancellationToken)
        : throw new ProviderException(ProviderErrorKind.AuthenticationUnavailable, "The address and the password cannot be decrypted any more.");
}

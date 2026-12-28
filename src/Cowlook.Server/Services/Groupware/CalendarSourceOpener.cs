using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Opens calendars that are not at the account's own server, whatever kind they are of.</summary>
internal sealed class CalendarSourceOpener(
    IExternalCalendarFactory servers, CalendarFeedClient feeds, ICalendarFeedReader reader, CalendarSourceProtector protector)
{
    /// <exception cref="ProviderException">The source cannot be reached or refuses the credential.</exception>
    public async Task<IExternalCalendars> OpenAsync(CalendarSourceKind kind, CalendarSourceAccess access, CancellationToken cancellationToken) => kind == CalendarSourceKind.Web
        ? new WebCalendarProvider(access.Address, feeds, reader)
        : await servers.OpenAsync(access.Address, new(access.UserName ?? "", access.Password ?? ""), cancellationToken);

    /// <inheritdoc cref="OpenAsync(CalendarSourceKind, CalendarSourceAccess, CancellationToken)"/>
    public Task<IExternalCalendars> OpenAsync(CalendarSourceDto source, CancellationToken cancellationToken) => protector.TryUnprotect(source.ProtectedAccess) is { } access
        ? OpenAsync(source.Kind, access, cancellationToken)
        : throw new ProviderException(ProviderErrorKind.AuthenticationUnavailable, "The address and the password cannot be decrypted any more.");
}

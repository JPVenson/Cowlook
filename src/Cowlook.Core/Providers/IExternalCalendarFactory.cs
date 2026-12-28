namespace Cowlook.Core.Providers;

/// <summary>Opens calendars at a CalDAV server that a person has named, unlike <see cref="IGroupwareProviderFactory"/>.</summary>
public interface IExternalCalendarFactory
{
    /// <summary>
    /// Looks for the calendars of the user. A server may keep them on another host of the same domain, as large ones do; the
    /// credential goes there too, and nowhere else.
    /// </summary>
    /// <exception cref="ProviderException">The server cannot be reached, refuses the credential or has no calendars.</exception>
    Task<IExternalCalendars> OpenAsync(Uri address, GroupwareCredential credential, CancellationToken cancellationToken);
}

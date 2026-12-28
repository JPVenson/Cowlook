using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Puts the events of a file into a calendar.</summary>
public interface ICalendarImportService
{
    /// <summary>
    /// Works for some seconds at most and says where to go on. Nothing is there twice afterwards, however often this is called with the
    /// same file.
    /// </summary>
    /// <param name="zone">IANA id of the zone of times that name none.</param>
    /// <param name="start">Number of the first event, from the answer to the request before.</param>
    /// <exception cref="Core.Errors.ResourceNotFoundException">The person has no such calendar.</exception>
    /// <exception cref="GroupwareRefusedException">The file is no calendar or too large, or the calendar is read-only.</exception>
    Task<CalendarImportResponse> ImportAsync(PrincipalScope scope, Guid calendarId, Stream file, string zone, int start, CancellationToken cancellationToken);
}

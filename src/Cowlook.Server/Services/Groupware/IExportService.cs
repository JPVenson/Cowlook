using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Calendars and address books as files that other programs read.</summary>
/// <exception cref="ResourceNotFoundException">It does not exist or belongs to somebody else.</exception>
public interface IExportService
{
    /// <summary>Events and tasks as the server has them, in one file. Only if some cannot be read it is an archive, with those beside the calendar.</summary>
    Task<ExportFile> ExportCalendarAsync(PrincipalScope scope, Guid calendarId, CancellationToken cancellationToken);

    Task<ExportFile> ExportBookAsync(PrincipalScope scope, Guid bookId, CancellationToken cancellationToken);
}

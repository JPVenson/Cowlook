using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Events of all calendars of a person (architecture/05, section 5.15).</summary>
/// <exception cref="ResourceNotFoundException">The event or the calendar does not exist or belongs to somebody else.</exception>
public interface IEventService
{
    Task<EventWindow> QueryAsync(PrincipalScope scope, EventQuery query, CancellationToken cancellationToken);

    Task<EventSearchResult> SearchAsync(PrincipalScope scope, EventSearch search, CancellationToken cancellationToken);

    /// <param name="occurrenceKey">Null for a single event or the whole series.</param>
    Task<EventDetail> GetAsync(PrincipalScope scope, Guid id, string? occurrenceKey, string zone, CancellationToken cancellationToken);

    /// <summary>A file that lies inside of an event.</summary>
    /// <param name="fileId">See <see cref="EventAttachment.FileId"/>.</param>
    Task<MessageFile> OpenFileAsync(PrincipalScope scope, Guid id, string fileId, CancellationToken cancellationToken);

    /// <summary>The event as a file for somebody else, without the people in it and everything personal.</summary>
    /// <param name="occurrenceKey">Null for a single event or the whole series.</param>
    Task<MessageFile> CopyAsync(PrincipalScope scope, Guid id, string? occurrenceKey, CancellationToken cancellationToken);

    Task<EventChangeResponse> CreateAsync(PrincipalScope scope, EventCreateRequest request, CancellationToken cancellationToken);

    /// <param name="ifMatch">The version the change was built on, or null.</param>
    Task<EventChangeResponse> ChangeAsync(PrincipalScope scope, Guid id, EventChangeRequest request, string? ifMatch, CancellationToken cancellationToken);

    /// <param name="extent"><c>all</c>, <c>this</c> or <c>following</c>.</param>
    Task DeleteAsync(PrincipalScope scope, Guid id, string extent, string? occurrenceKey, string? ifMatch, CancellationToken cancellationToken);

    Task MoveAsync(PrincipalScope scope, Guid id, ItemMoveRequest request, CancellationToken cancellationToken);

    /// <summary>Answers an invitation that is in the calendar.</summary>
    Task<EventChangeResponse> AnswerAsync(PrincipalScope scope, Guid id, EventAnswerRequest request, CancellationToken cancellationToken);
}

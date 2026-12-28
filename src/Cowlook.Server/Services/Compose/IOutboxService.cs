using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Compose;

public interface IOutboxService
{
    /// <summary>Hands a draft over for sending. From then on it is locked until the message has left or somebody stops it.</summary>
    /// <returns>Null if the draft has another version by now.</returns>
    Task<OutboxItem?> SendAsync(PrincipalScope scope, Guid draftId, SendRequest request, CancellationToken cancellationToken);

    /// <summary>What is on its way, what waits for a decision, and what has ended lately.</summary>
    Task<IReadOnlyList<OutboxItem>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Stops a message that has not begun to leave. The draft can be edited again.</summary>
    Task<OutboxItem> CancelAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    Task<OutboxItem> ResolveAsync(PrincipalScope scope, Guid id, string decision, CancellationToken cancellationToken);

    /// <param name="sendAt">When the message leaves instead, or null for now.</param>
    /// <exception cref="Core.Errors.RequestRefusedException">It has begun to leave.</exception>
    Task<OutboxItem> RescheduleAsync(PrincipalScope scope, Guid id, DateTimeOffset? sendAt, CancellationToken cancellationToken);

    /// <summary>Stores the copy of a message that has left, if that has failed before.</summary>
    Task<OutboxItem> StoreSentCopyAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>The message as it left, or was to leave, with its hidden recipients.</summary>
    /// <exception cref="Core.Errors.ResourceNotFoundException">There is nothing to decide about it, so nothing was kept.</exception>
    Task<MessageFile> OpenMessageAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);
}

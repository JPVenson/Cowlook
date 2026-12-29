using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

public interface IMessageListService
{
    /// <exception cref="Core.Errors.ResourceNotFoundException">A folder does not exist or belongs to somebody else.</exception>
    Task<MessageWindow> QueryAsync(PrincipalScope scope, MessageQuery query, CancellationToken cancellationToken);

    /// <summary>How many messages several lists have.</summary>
    Task<MessageCounts> CountAsync(PrincipalScope scope, MessageCountRequest request, CancellationToken cancellationToken);

    /// <summary>The messages of everything a list shows.</summary>
    /// <exception cref="Core.Errors.ResourceNotFoundException">A folder does not exist or belongs to somebody else.</exception>
    Task<IReadOnlyList<MessageId>> ResolveAsync(PrincipalScope scope, MessageListTarget target, CancellationToken cancellationToken);

    Task<IReadOnlyList<MessageSummary>> ListAsync(PrincipalScope scope, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    Task<MessageDetail?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <returns>The conversation, or null if it has no message any more.</returns>
    Task<ThreadResponse?> FindThreadAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);
}

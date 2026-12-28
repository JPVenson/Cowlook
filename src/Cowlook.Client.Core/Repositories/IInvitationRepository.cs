using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IInvitationRepository
{
    Task<InvitationCard> GetAsync(Guid messageId, string zone, CancellationToken cancellationToken);

    Task<InvitationCard> RespondAsync(Guid messageId, InvitationAnswerRequest request, CancellationToken cancellationToken);

    Task<InvitationCard> ApplyAsync(Guid messageId, InvitationApplyRequest request, CancellationToken cancellationToken);
}

using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpInvitationRepository(ApiClient api) : IInvitationRepository
{
    public Task<InvitationCard> GetAsync(Guid messageId, string zone, CancellationToken cancellationToken) => api.GetAsync(
        $"{Routes.Messages}/{messageId}/{Routes.Invitation}?zone={Uri.EscapeDataString(zone)}", CowlookJsonContext.Default.InvitationCard, cancellationToken);

    public Task<InvitationCard> RespondAsync(Guid messageId, InvitationAnswerRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, $"{Routes.Messages}/{messageId}/{Routes.InvitationRespond}", request, CowlookJsonContext.Default.InvitationAnswerRequest,
        CowlookJsonContext.Default.InvitationCard, cancellationToken);

    public Task<InvitationCard> ApplyAsync(Guid messageId, InvitationApplyRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, $"{Routes.Messages}/{messageId}/{Routes.InvitationApply}", request, CowlookJsonContext.Default.InvitationApplyRequest,
        CowlookJsonContext.Default.InvitationCard, cancellationToken);
}

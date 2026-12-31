using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Mail;

internal sealed class TrustedSenderService(ITrustedSenderRepository senders, IUnitOfWork unitOfWork, TimeProvider clock) : ITrustedSenderService
{
    public async Task<IReadOnlyList<TrustedSender>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        [.. (await senders.ListAsync(scope, cancellationToken)).Select(address => new TrustedSender(address))];

    public async Task AddAsync(PrincipalScope scope, string address, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
            await senders.PutAsync(scope, address.Trim().ToLowerInvariant(), clock.GetUtcNow(), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            // Another tab was faster.
        }
    }

    public Task RemoveAsync(PrincipalScope scope, string address, CancellationToken cancellationToken) =>
        senders.DeleteAsync(scope, address.Trim().ToLowerInvariant(), cancellationToken);

    public Task RemoveAllAsync(PrincipalScope scope, CancellationToken cancellationToken) => senders.DeleteAllAsync(scope, cancellationToken);
}

using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

public interface ITrustedSenderService
{
    Task<IReadOnlyList<TrustedSender>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task AddAsync(PrincipalScope scope, string address, CancellationToken cancellationToken);

    Task RemoveAsync(PrincipalScope scope, string address, CancellationToken cancellationToken);

    Task RemoveAllAsync(PrincipalScope scope, CancellationToken cancellationToken);
}

using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IProtectionRepository
{
    Task<MailProtection> GetAsync(Guid accountId, CancellationToken cancellationToken);

    Task<MailProtection> ChangeAsync(Guid accountId, MailProtectionPatch patch, CancellationToken cancellationToken);
}

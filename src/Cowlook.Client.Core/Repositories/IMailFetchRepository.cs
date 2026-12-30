using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IMailFetchRepository
{
    Task<MailFetchList> ListAsync(Guid accountId, CancellationToken cancellationToken);

    Task<MailFetchList> AddAsync(Guid accountId, MailFetchRequest request, CancellationToken cancellationToken);

    Task<MailFetchList> ChangeAsync(Guid accountId, int id, MailFetchPatch patch, CancellationToken cancellationToken);

    Task<MailFetchList> DeleteAsync(Guid accountId, int id, CancellationToken cancellationToken);
}

using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>Mail the mail server fetches from a mailbox somewhere else (architecture/02, section 5.9). Every change answers with everything.</summary>
/// <exception cref="ResourceNotFoundException">There is no such account, or it fetches no such mail.</exception>
/// <exception cref="RequestRefusedException">It is an account of another server, or there is a reason against a new one.</exception>
/// <exception cref="BackEndUnavailableException">mailcow did not answer.</exception>
public interface IMailFetchService
{
    Task<MailFetchList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    Task<MailFetchList> AddAsync(PrincipalScope scope, Guid accountId, MailFetchRequest request, CancellationToken cancellationToken);

    Task<MailFetchList> ChangeAsync(PrincipalScope scope, Guid accountId, int id, MailFetchPatch patch, CancellationToken cancellationToken);

    /// <summary>What has come stays.</summary>
    Task<MailFetchList> DeleteAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken);
}

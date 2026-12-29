using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>Messages the spam filter has held back. Only mailcow has them, and only the operator decides whether they are shown here.</summary>
/// <exception cref="RequestRefusedException">The account has no quarantine here.</exception>
/// <exception cref="ResourceNotFoundException">There is no such account, or no such message for it.</exception>
/// <exception cref="BackEndUnavailableException">mailcow or the broker did not answer.</exception>
public interface IQuarantineService
{
    Task<QuarantineList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    Task<QuarantinePreview> PreviewAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken);

    /// <summary>Has it delivered. It arrives like any other message.</summary>
    Task ReleaseAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken);

    Task DeleteAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken);
}

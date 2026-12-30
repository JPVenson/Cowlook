using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Mail;

/// <summary>Clears away old messages once a day, as people have ordered it (specs/ui-02, section 8.15).</summary>
public interface ICleanUpService
{
    /// <exception cref="Core.Errors.ResourceNotFoundException">There is no such account.</exception>
    Task<CleanUpList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    /// <exception cref="Core.Errors.ResourceNotFoundException">There is no such account or folder.</exception>
    /// <exception cref="Core.Errors.RequestRefusedException">Not in this folder, or there are too many.</exception>
    Task<CleanUpList> AddAsync(PrincipalScope scope, Guid accountId, CleanUpRequest request, CancellationToken cancellationToken);

    Task<CleanUpList> DeleteAsync(PrincipalScope scope, Guid accountId, Guid id, CancellationToken cancellationToken);

    /// <summary>Does it now, and notes that.</summary>
    /// <returns>How many messages were cleared away.</returns>
    Task<int> RunAsync(CleanUpDto cleanUp, CancellationToken cancellationToken);
}

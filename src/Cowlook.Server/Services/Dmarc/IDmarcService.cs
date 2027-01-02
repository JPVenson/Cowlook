using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Dmarc;

public interface IDmarcService
{
    /// <param name="domain">Null for the one with most mail.</param>
    Task<DmarcOverview> GetAsync(PrincipalScope scope, Guid accountId, string? domain, int days, CancellationToken cancellationToken);

    Task<DmarcOverview> SetUpAsync(PrincipalScope scope, Guid accountId, DmarcSetupRequest request, CancellationToken cancellationToken);

    /// <summary>Ends it and deletes what was stored. The messages stay where they are.</summary>
    Task EndAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    /// <summary>Looks through what has come to the address since the last time. For the worker.</summary>
    /// <returns>How many new reports there were.</returns>
    Task<int> RunAsync(DmarcMailboxDto mailbox, CancellationToken cancellationToken);
}

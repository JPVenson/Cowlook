using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>What the operator may see and do across all people (architecture/12, section 7.2). No request of a browser may use it.</summary>
public interface IOperatorRepository
{
    /// <param name="address">In lower case, as mailcow keeps them. Null lists everybody.</param>
    Task<IReadOnlyList<PrincipalOverviewDto>> ListPrincipalsAsync(string? address, CancellationToken cancellationToken);

    Task<StoreNumbersDto> CountAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The audit log from a moment on, the oldest first.</summary>
    IAsyncEnumerable<AuditEventDto> ReadAuditAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// After a restore: what was on its way may have left after the backup, so nothing is sent before its author decides, and no
    /// token from before the restore may match.
    /// </summary>
    /// <returns>How many messages wait for a decision now.</returns>
    Task<int> HoldAfterRestoreAsync(CancellationToken cancellationToken);
}

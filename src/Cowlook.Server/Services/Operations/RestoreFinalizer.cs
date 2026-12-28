using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Makes a restored database safe to run (architecture/12, section 7.7). A message that was waiting when the backup was made has
/// probably left since then, so nothing goes out on a guess (D-18).
/// </summary>
internal sealed class RestoreFinalizer(IOperatorRepository store, IAuditRepository audit, IUnitOfWork unitOfWork, TimeProvider clock)
{
    /// <returns>How many messages wait for a decision of their author.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var held = await store.HoldAfterRestoreAsync(cancellationToken);
        audit.Add(new(clock.GetUtcNow(), AuditEvents.RestoreFinalized));
        await transaction.CommitAsync(cancellationToken);
        return held;
    }
}

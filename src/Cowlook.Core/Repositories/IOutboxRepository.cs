using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IOutboxRepository
{
    /// <summary>Operations that are not over, and those that ended after the time given. The latest first.</summary>
    Task<IReadOnlyList<SendOperationDto>> ListAsync(PrincipalScope scope, DateTimeOffset endedAfter, CancellationToken cancellationToken);

    Task<SendOperationDto?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>The copies for hidden recipients that wait for the operation.</summary>
    Task<IReadOnlyList<SendOperationDto>> ListHeldAsync(PrincipalScope scope, Guid partOf, CancellationToken cancellationToken);

    void Add(AccountScope scope, SendOperationDto operation);

    /// <summary>Stores a new state, unless somebody else has changed the old one meanwhile.</summary>
    /// <param name="expectedStates">States in which the change is allowed.</param>
    Task<bool> UpdateAsync(AccountScope scope, SendOperationDto operation, IReadOnlyCollection<string> expectedStates, CancellationToken cancellationToken);

    /// <summary>What has to be worked on by the time given, for everybody. For the worker only.</summary>
    Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Accounts with a message that has not left and is due before the time given. For the exchange with the broker only.</summary>
    Task<IReadOnlySet<AccountId>> ListAccountsWithPendingAsync(DateTimeOffset dueBefore, CancellationToken cancellationToken);

    /// <summary>Messages of unknown fate that have turned up in the mailbox of the sender, for everybody. For the worker only.</summary>
    /// <param name="createdAfter">Older ones are left to the person.</param>
    Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListArrivedAsync(DateTimeOffset createdAfter, CancellationToken cancellationToken);

    /// <summary>When the next one is due, or null.</summary>
    Task<DateTimeOffset?> FindNextDueAsync(CancellationToken cancellationToken);

    /// <summary>Lets everything of the person that waits for a later time be tried now.</summary>
    Task BringForwardAsync(PrincipalScope scope, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// What is called running although nobody works on it is due again, except where the message had begun to leave. That happens when the
    /// server or the database has stopped in between.
    /// </summary>
    /// <param name="busy">Accounts somebody works on.</param>
    Task RecoverAsync(IReadOnlyCollection<AccountId> busy, DateTimeOffset now, CancellationToken cancellationToken);

    Task DeleteEndedAsync(DateTimeOffset before, CancellationToken cancellationToken);
}

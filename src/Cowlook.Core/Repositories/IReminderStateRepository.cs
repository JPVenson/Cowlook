using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IReminderStateRepository
{
    Task<IReadOnlyList<ReminderStateDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task PutAsync(AccountScope scope, ReminderStateDto state, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Removes states whose reminders nobody will see again.</summary>
    Task DeleteExpiredAsync(AccountScope scope, DateTimeOffset now, CancellationToken cancellationToken);
}

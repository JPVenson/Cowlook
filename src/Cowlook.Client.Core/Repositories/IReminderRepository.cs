using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IReminderRepository
{
    Task<ReminderListResponse> ListAsync(string zone, CancellationToken cancellationToken);

    Task SnoozeAsync(ReminderSnoozeRequest request, CancellationToken cancellationToken);

    Task DismissAsync(ReminderDismissRequest request, CancellationToken cancellationToken);
}

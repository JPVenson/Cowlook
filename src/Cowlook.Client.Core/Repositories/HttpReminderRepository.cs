using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpReminderRepository(ApiClient api) : IReminderRepository
{
    public Task<ReminderListResponse> ListAsync(string zone, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Reminders}?zone={Uri.EscapeDataString(zone)}", CowlookJsonContext.Default.ReminderListResponse, cancellationToken);

    public Task SnoozeAsync(ReminderSnoozeRequest request, CancellationToken cancellationToken) =>
        api.PostAsync(Routes.ReminderSnooze, request, CowlookJsonContext.Default.ReminderSnoozeRequest, cancellationToken);

    public Task DismissAsync(ReminderDismissRequest request, CancellationToken cancellationToken) =>
        api.PostAsync(Routes.ReminderDismiss, request, CowlookJsonContext.Default.ReminderDismissRequest, cancellationToken);
}

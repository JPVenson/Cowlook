using Cowlook.Core.Calendar;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// Finishes "this and all following" where the server has stopped between its two writes (architecture/09, section 8.7). Until then the
/// person sees the later appointments twice.
/// </summary>
internal sealed partial class SplitRepair(CalendarObjectWriter writer, ICalendarObjectEditor editor, ILogger<SplitRepair> logger)
{
    /// <summary>To be called with the turn of the account, right after its calendars have been read.</summary>
    public async Task RunAsync(IGroupwareProviders providers, IServiceProvider services, AccountScope account)
    {
        var items = services.GetRequiredService<ICalendarItemRepository>();
        foreach (var note in await items.ListSplitsAsync(account, CancellationToken.None))
        {
            try
            {
                // Without the new series the old one stays as it is, so that no appointment is lost.
                if (await items.FindByUidAsync(account, UidKey.From(note.Following.ToString("D")), CancellationToken.None) is not [])
                {
                    await writer.UpdateAsync(providers, services, account, note.Id, null, DateTimeZone.Utc, (text, context) => EndBefore(text, note.OccurrenceKey, context), (_, _) => false,
                        (_, _) => Task.FromResult(new Contracts.CurrentState()));
                    LogRepaired(account.AccountId.Value, note.Id.Value);
                }
            }
            catch (ProviderException exception) when (exception.Kind is not (ProviderErrorKind.Rejected or ProviderErrorKind.PermissionDenied or ProviderErrorKind.NotSupported))
            {
                LogPostponed(account.AccountId.Value, exception.Message);
                return;
            }
            catch (Exception exception) when (exception is ProviderException or GroupwareRefusedException or ResourceNotFoundException)
            {
                // It cannot be done, now or later. Both series are there to be seen, and the person can delete one.
                LogGivenUp(account.AccountId.Value, note.Id.Value, exception.Message);
            }

            await items.ForgetSplitAsync(account, note.Id, CancellationToken.None);
        }
    }

    private string EndBefore(string text, string key, EditContext context)
    {
        try
        {
            return editor.TruncateSeries(text, key, context) ?? text;
        }
        catch (CalendarEditException exception) when (exception.Problem == CalendarEditProblem.OccurrenceNotFound)
        {
            // It had ended there already, and only the note was left.
            return text;
        }
    }

    [LoggerMessage(727, LogLevel.Information, "Series {EventId} of account {AccountId} had been divided by half and is in order again.")]
    private partial void LogRepaired(Guid accountId, Guid eventId);

    [LoggerMessage(728, LogLevel.Information, "A divided series of account {AccountId} waits for the server: {Reason}")]
    private partial void LogPostponed(Guid accountId, string reason);

    [LoggerMessage(729, LogLevel.Warning, "Series {EventId} of account {AccountId} stays divided by half: {Reason}")]
    private partial void LogGivenUp(Guid accountId, Guid eventId, string reason);
}

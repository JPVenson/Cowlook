using Cowlook.Core.Broker;
using Cowlook.Providers.Mailcow.Api;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>Does the verb <c>app-password sweep</c> (architecture/12, section 7.2). It can be repeated at any time.</summary>
internal sealed partial class GrantSweeper(IMailcowApi api, GrantKeeper keeper, GrantList grants, ILogger<GrantSweeper> logger) : IGrantSweeper
{
    /// <summary>One mailbox may have a problem of its own. After so many in a row it is mailcow that has one.</summary>
    private const int FailuresInARow = 3;

    public async Task<SweepResult> SweepAsync(bool isEverywhere, CancellationToken cancellationToken)
    {
        var result = new SweepResult();
        try
        {
            var mailboxes = isEverywhere ? await api.ListMailboxesAsync(cancellationToken) : [.. grants.All.Select(grant => grant.Mailbox).Distinct(StringComparer.Ordinal)];
            var failures = 0;
            foreach (var mailbox in mailboxes)
            {
                try
                {
                    var (removed, switchedOff) = await SweepAsync(mailbox, isEverywhere, cancellationToken);
                    result = result with { Mailboxes = result.Mailboxes + 1, Removed = result.Removed + removed, SwitchedOff = result.SwitchedOff + switchedOff };
                    failures = 0;
                }
                catch (MailcowUnavailableException exception)
                {
                    result = result with { Mailboxes = result.Mailboxes + 1, Failed = result.Failed + 1 };
                    if (++failures == FailuresInARow)
                    {
                        throw;
                    }

                    LogFailure(exception);
                }
            }
        }
        catch (Exception exception) when (exception is MailcowUnavailableException or MailcowRefusedException)
        {
            LogFailure(exception);
            result = result with { Problem = exception.Message };
        }

        LogSwept(result.Removed, result.Mailboxes);
        return result;
    }

    private async Task<(int Removed, int SwitchedOff)> SweepAsync(string mailbox, bool isEverywhere, CancellationToken cancellationToken)
    {
        using var _ = await keeper.LockAsync(mailbox, cancellationToken);
        var (removed, switchedOff) = (0, 0);
        foreach (var entry in (await api.ListAppPasswordsAsync(mailbox, cancellationToken)).Where(entry => keeper.IsOwn(entry.Name)))
        {
            var grant = grants.All.FirstOrDefault(grant => grant.EntryName == entry.Name);
            if (!entry.IsActive)
            {
                switchedOff++;
            }
            else if (grant is null || isEverywhere)
            {
                await api.DeleteAppPasswordAsync(entry.Id, cancellationToken);
                removed++;
                if (grant is not null)
                {
                    keeper.NoteRemoved(grant);
                }
            }
        }

        return (removed, switchedOff);
    }

    [LoggerMessage(630, LogLevel.Information, "The operator had {Removed} app passwords removed from {Mailboxes} mailboxes.", EventName = "AppPasswordsSwept")]
    private partial void LogSwept(int removed, int mailboxes);

    [LoggerMessage(631, LogLevel.Warning, "mailcow did not do what was asked.", EventName = "AppPasswordDeleteFailed")]
    private partial void LogFailure(Exception exception);
}

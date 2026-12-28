using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Brings messages back at the time somebody has chosen. The message gets the present time as its arrival, so it stands at the top
/// like a new one, and other programs see it there as well.
/// </summary>
internal sealed partial class SnoozeWorker(IServiceScopeFactory scopes, IMailboxEngine engine, ComposeFiles files, TimeProvider clock, ILogger<SnoozeWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(20);

    /// <summary>For a mailbox that cannot be reached, for example because the person has signed out everywhere.</summary>
    private static readonly TimeSpan AfterFailure = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<AccountId, DateTimeOffset> _pauses = new();

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SnoozeDto> due;
        var now = clock.GetUtcNow();
        await using (var services = scopes.CreateAsyncScope())
        {
            due = await services.ServiceProvider.GetRequiredService<ISnoozeRepository>().ListDueAsync(now, cancellationToken);
        }

        foreach (var group in due.Where(snooze => !_pauses.TryGetValue(snooze.Account.AccountId, out var until) || until <= now).GroupBy(snooze => snooze.Account))
        {
            try
            {
                var isDone = true;
                foreach (var snooze in group)
                {
                    isDone &= await engine.RunAsync(group.Key, JobPriority.Delivery, (store, services) => ReturnAsync(store, services, snooze), cancellationToken);
                }

                if (isDone)
                {
                    _pauses.TryRemove(group.Key.AccountId, out _);
                }
                else
                {
                    _pauses[group.Key.AccountId] = now + Round;
                }

                engine.RequestSync(group.Key);
            }
            catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException or FolderChangedException or IOException)
            {
                _pauses[group.Key.AccountId] = now + AfterFailure;
                LogPostponed(exception.Message);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Round, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException { InnerException: DbException })
            {
                LogPostponed(exception.Message);
            }
        }
    }

    /// <returns>False if nobody can tell yet where the message is.</returns>
    private async Task<bool> ReturnAsync(IMailStore store, IServiceProvider services, SnoozeDto snooze)
    {
        var principal = new PrincipalScope(snooze.Account.PrincipalId);
        var folders = await services.GetRequiredService<IFolderRepository>().ListAsync(principal, [snooze.Account.AccountId], CancellationToken.None);
        var waiting = folders.FirstOrDefault(folder => folder.Role == FolderRoles.Snoozed);

        if (folders.All(folder => folder.Role != FolderRoles.Inbox) || waiting is { Cursor: null })
        {
            // The folders of this mailbox have not been read yet, for example after the store was emptied or restored from a backup.
            return false;
        }

        // Somebody who has taken the message out of the folder does not want to be reminded any more.
        if (waiting?.Cursor is { } cursor && await store.FindAsync(waiting.Path, snooze.InternetMessageId, CancellationToken.None) is { } uid)
        {
            var target = folders.FirstOrDefault(folder => folder.Path == snooze.ReturnPath && folder.IsSelectable) ?? folders.First(folder => folder.Role == FolderRoles.Inbox);

            // It is there already if the last attempt broke off after storing it. It can also be another one with the same id, for example of
            // a mailing list. So nothing is deleted then: at worst there are two.
            if (await store.FindAsync(target.Path, snooze.InternetMessageId, CancellationToken.None) is not null)
            {
                await store.MoveAsync(new(waiting.Path, cursor.UidValidity, [uid]), target.Path, CancellationToken.None);
            }
            else
            {
                await using var content = files.CreateTemporary();
                await store.ReadContentAsync(waiting.Path, cursor.UidValidity, uid, content, CancellationToken.None);
                content.Position = 0;
                var stored = await store.AppendAsync(target.Path, content, isDraft: false, clock.GetUtcNow(), CancellationToken.None, isRead: false);
                await CopyMarksAsync(store, services, snooze.Account, waiting.Id, uid, target.Path, stored);
                await store.DeleteAsync(new(waiting.Path, cursor.UidValidity, [uid]), CancellationToken.None);
            }
        }

        await services.GetRequiredService<ISnoozeRepository>().DeleteAsync(snooze.Account, snooze.Id, CancellationToken.None);
        return true;
    }

    private static async Task CopyMarksAsync(IMailStore store, IServiceProvider services, AccountScope account, FolderId folder, long uid, string target, AppendedMessage stored)
    {
        var messages = services.GetRequiredService<IMessageRepository>();
        if (stored is not { UidValidity: { } validity, Uid: { } newUid } || !(await messages.FindByUidAsync(account, folder, [uid], CancellationToken.None)).TryGetValue(uid, out var id)
            || await messages.ListAsync(new(account.PrincipalId), [id], CancellationToken.None) is not [var message])
        {
            return;
        }

        var keywords = message.Keywords.Where(keyword => keyword is not (MessageMarks.PinKeyword or "$forwarded")).ToArray();
        await store.ChangeMarksAsync(new(target, validity, [newUid]), new(IsFlagged: message.IsFlagged ? true : null, IsAnswered: message.IsAnswered ? true : null,
            IsForwarded: message.IsForwarded ? true : null, IsPinned: message.IsPinned ? true : null, Added: keywords), CancellationToken.None);
    }

    [LoggerMessage(780, LogLevel.Information, "Messages could not be brought back yet: {Reason}")]
    private partial void LogPostponed(string reason);
}

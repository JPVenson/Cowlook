using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Brings messages from one mailbox into another one of the same person. No mail server can do that by itself, so each message is read
/// here, stored there, and only then deleted. Whatever breaks off in between leaves a message twice and never loses one.
/// </summary>
internal sealed partial class MessageTransfer(IMessageRepository messages, IMailboxEngine engine, ComposeFiles files, ILogger<MessageTransfer> logger)
{
    /// <param name="chunk">Messages of one folder.</param>
    /// <param name="isMove">The messages do not stay where they are.</param>
    /// <param name="mayGoOn">Asked after each message, because each of them takes a while.</param>
    /// <returns>The messages that are done.</returns>
    /// <exception cref="RequestRefusedException">One of them is a draft, or the person may not take messages away from there.</exception>
    public async Task<IReadOnlyList<MessageTargetDto>> RunAsync(
        PrincipalScope scope, FolderDto source, FolderDto target, IReadOnlyList<MessageTargetDto> chunk, bool isMove, Func<bool> mayGoOn, CancellationToken cancellationToken)
    {
        if (source.Role == FolderRoles.Drafts || target.Role == FolderRoles.Drafts)
        {
            throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount, "A draft goes to another mailbox with its sender.");
        }

        if (isMove && source.Rights is { } rights && !rights.HasFlag(FolderRights.Delete | FolderRights.Expunge))
        {
            // Asked before, or the message would be there twice.
            throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount, "Nothing can be taken away from this folder.");
        }

        var into = new AccountScope(scope.PrincipalId, target.AccountId);
        var known = (await messages.ListAsync(scope, [.. chunk.Select(message => message.Id)], cancellationToken)).ToDictionary(message => message.Id);
        var done = new List<MessageTargetDto>();
        try
        {
            foreach (var message in chunk.Where(message => known.ContainsKey(message.Id)))
            {
                await BringAsync(message, known[message.Id], into, target.Path, cancellationToken);
                if (isMove)
                {
                    try
                    {
                        await TakeAwayAsync(message);
                    }
                    catch (BackEndUnavailableException)
                    {
                        // Once more over a new connection, because it is there twice now.
                        await TakeAwayAsync(message);
                    }
                }

                done.Add(message);
                if (!mayGoOn())
                {
                    break;
                }
            }
        }
        catch (Exception exception) when (done.Count != 0 && exception is BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException or FolderChangedException)
        {
            // What is done is told. The next request finds out whether it is still like that.
            LogStop(done.Count, chunk.Count, exception.Message);
        }

        engine.RequestSync(into);
        return done;
    }

    private async Task BringAsync(MessageTargetDto message, MessageDto facts, AccountScope into, string path, CancellationToken cancellationToken)
    {
        await using var content = files.CreateTemporary();
        await engine.RunAsync(message.Account, JobPriority.Command, async (store, _) =>
        {
            await store.ReadContentAsync(message.Path, message.UidValidity, message.Uid, content, CancellationToken.None);
            return true;
        }, cancellationToken);
        content.Position = 0;

        // From here on it is not given up halfway, or nobody would know whether the message is there.
        await engine.RunAsync(into, JobPriority.Command, async (store, _) =>
        {
            var place = await store.AppendAsync(path, content, isDraft: false, facts.ReceivedAt, CancellationToken.None, isRead: message.IsSeen);
            var marks = new MarkChange(IsFlagged: message.IsFlagged ? true : null, IsAnswered: facts.IsAnswered ? true : null, IsForwarded: facts.IsForwarded ? true : null, IsPinned: message.IsPinned ? true : null,
                Added: [.. message.Keywords.Where(keyword => keyword != MessageMarks.PinKeyword && keyword != "$forwarded")]);
            if (place is { UidValidity: { } validity, Uid: { } uid } && marks is not { IsFlagged: null, IsAnswered: null, IsForwarded: null, IsPinned: null, Added.Count: 0 })
            {
                try
                {
                    await store.ChangeMarksAsync(new(path, validity, [uid]), marks, CancellationToken.None);
                }
                catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException or FolderChangedException)
                {
                    // The message is there, and that counts. A flag can be set again.
                    LogMarks(exception.Message);
                }
            }

            return true;
        }, CancellationToken.None);
    }

    private Task<bool> TakeAwayAsync(MessageTargetDto message) => engine.RunAsync(message.Account, JobPriority.Command, async (store, services) =>
    {
        await store.DeleteAsync(new(message.Path, message.UidValidity, [message.Uid]), CancellationToken.None);
        await MessageActionService.StoreAsync(services, message.Account, [message.FolderId],
            change => services.GetRequiredService<IMessageRepository>().RemoveAsync(message.Account, message.FolderId, [message.Uid], change, CancellationToken.None), CancellationToken.None);
        return true;
    }, CancellationToken.None);

    [LoggerMessage(792, LogLevel.Information, "{Done} of {All} messages reached the other mailbox: {Reason}", EventName = "TransferStopped")]
    private partial void LogStop(int done, int all, string reason);

    [LoggerMessage(793, LogLevel.Information, "A message reached the other mailbox without its marks: {Reason}", EventName = "TransferWithoutMarks")]
    private partial void LogMarks(string reason);
}

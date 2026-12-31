using System.Data.Common;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Compose;

/// <summary>
/// Takes one message as far as it gets (plan/00-r1-core, section 8.4). Every stage is in the store before it begins. The moment
/// that matters is the first byte of the message: before it a repetition is harmless, after it nothing is repeated without somebody deciding it.
/// </summary>
internal sealed partial class SendJob(
    IOutboxRepository outbox, IDraftRepository drafts, IIdentityRepository identities, IAccountRepository accounts, IPeopleRepository people, IBackEndCredentialProvider credentials, MailServers servers, IMailTransport transport, RefusedCredentials refusals, IMailboxEngine engine, MessageBuilder builder, SentCopies copies, DraftCopier copier, ComposeFiles files,
    IAuditRepository audit, IUnitOfWork unitOfWork, IChangeScopeRepository changes, ChangePublisher publisher, IServiceScopeFactory scopes, TimeProvider clock, ILogger<SendJob> logger)
{
    private static readonly TimeSpan[] Pauses =
        [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1)];

    public async Task RunAsync(AccountScope account, Guid id)
    {
        var scope = new PrincipalScope(account.PrincipalId);
        if (await outbox.FindAsync(scope, id, CancellationToken.None) is not { } item || item.State is not (SendStates.Scheduled or SendStates.Waiting))
        {
            return;
        }

        if (item.Stage == SendStages.Submitted)
        {
            await CompleteAsync(account, item);
            return;
        }

        BackEndCredential? credential;
        try
        {
            credential = await credentials.FindAsync(account, CancellationToken.None);
        }
        catch (BackEndUnavailableException exception)
        {
            // The provider that gives out access tokens. Nothing has begun yet.
            await StoreAsync(account, item with { State = SendStates.Waiting, Attempts = item.Attempts + 1, NextAttemptAt = clock.GetUtcNow() + PauseAfter(item.Attempts + 1), Problem = ProblemCodes.ProviderUnreachable, Detail = exception.Message },
                SendStates.Scheduled, SendStates.Waiting);
            return;
        }

        if (credential is null)
        {
            await FailAsync(account, item, ProblemCodes.AccessEnded, null);
            return;
        }

        if (clock.GetUtcNow() >= item.Deadline)
        {
            await FailAsync(account, item, item.Problem ?? ProblemCodes.ProviderUnreachable, item.Detail);
            return;
        }

        if (!await refusals.MayTryAsync(account, credential, CancellationToken.None))
        {
            // Either the access has just ended, and the next attempt finds no credential, or nobody can tell yet.
            await StoreAsync(account, item with { State = SendStates.Waiting, Attempts = item.Attempts + 1, NextAttemptAt = clock.GetUtcNow() + PauseAfter(item.Attempts + 1), Problem = ProblemCodes.ProviderUnreachable },
                SendStates.Scheduled, SendStates.Waiting);
            return;
        }

        // From here on nobody can stop it but by the state in the store.
        item = item with { State = SendStates.Running, Stage = SendStages.Building, Attempts = item.Attempts + 1, NextAttemptAt = null };
        if (!await StoreAsync(account, item, SendStates.Scheduled, SendStates.Waiting))
        {
            return;
        }

        var path = files.PathOfMessage(item.Id);
        try
        {
            if (!File.Exists(path))
            {
                item = await BuildAsync(account, scope, item, path);
            }
        }
        catch (RequestRefusedException exception)
        {
            await FailAsync(account, item, exception.Code, exception.Detail);
            return;
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or CredentialRefusedException or FolderChangedException or IOException)
        {
            await PostponeAsync(account, item, ProblemCodes.ProviderUnreachable, exception.Message);
            return;
        }

        item = item with { Stage = SendStages.Submitting };
        await StoreAsync(account, item, SendStates.Running);
        await using var message = ComposeFiles.Open(path);
        var result = await transport.SubmitAsync(credential, new(item.FromAddress, item.Recipients, message, message.Length), async () =>
        {
            item = item with { DataStartedAt = clock.GetUtcNow() };
            if (!await StoreAsync(account, item, SendStates.Running))
            {
                throw new IOException("The start of the transmission could not be noted.");
            }
        }, CancellationToken.None);
        LogResult(item.Id, result.Outcome);
        switch (result.Outcome)
        {
            case SubmissionOutcome.Accepted:
                item = item with { Stage = SendStages.Submitted, Detail = result.Reply, Problem = null };
                if (!await IsOwnAddressAsync(account, item.FromAddress))
                {
                    audit.Add(new(clock.GetUtcNow(), AuditEvents.SendAccepted, item.FromAddress, account.PrincipalId, account.AccountId, Detail: $"{item.Recipients.Count} recipients, {item.InternetMessageId}"));
                }

                await StoreAsync(account, item, SendStates.Running);
                await CompleteAsync(account, item);
                break;
            case SubmissionOutcome.Refused:
                if (result.Problem == SubmissionProblem.SenderRefused)
                {
                    audit.Add(new(clock.GetUtcNow(), AuditEvents.SendDenied, item.FromAddress, account.PrincipalId, account.AccountId));
                    await NoteRefusalAsync(account, item.FromAddress);
                }

                await FailAsync(account, item, ToCode(result.Problem), result.RefusedRecipients is { Count: > 0 } refused ? $"{string.Join(", ", refused)}: {result.Reply}" : result.Reply);
                break;
            case SubmissionOutcome.Unknown:
                audit.Add(new(clock.GetUtcNow(), AuditEvents.SendUnknown, item.FromAddress, account.PrincipalId, account.AccountId, Detail: item.InternetMessageId));
                await StoreAsync(account, item with { State = SendStates.Unknown, NextAttemptAt = null, Detail = result.Reply }, SendStates.Running);
                break;
            case SubmissionOutcome.CredentialRefused:
                refusals.Note(credential);
                await PostponeAsync(account, item with { DataStartedAt = null }, ProblemCodes.ProviderUnreachable, result.Reply);
                break;
            default:
                await PostponeAsync(account, item with { DataStartedAt = null }, ProblemCodes.ProviderUnreachable, result.Reply);
                break;
        }
    }

    private static string ToCode(SubmissionProblem problem) => problem switch
    {
        SubmissionProblem.SenderRefused => ProblemCodes.SenderDenied,
        SubmissionProblem.RecipientRefused => ProblemCodes.RecipientRefused,
        SubmissionProblem.TooManyRecipients => ProblemCodes.TooManyRecipients,
        SubmissionProblem.TooLarge => ProblemCodes.MessageTooLarge,
        _ => ProblemCodes.MessageRefused
    };

    private async Task<SendOperationDto> BuildAsync(AccountScope account, PrincipalScope scope, SendOperationDto item, string path)
    {
        var draft = await drafts.FindAsync(scope, item.DraftId, CancellationToken.None) ?? throw new RequestRefusedException(ProblemCodes.MessageRefused, "The draft is gone.");
        if (draft.Signs || draft.Encrypts || item.PartOf is not null)
        {
            // It was signed and encrypted when the person sent it, and that file is gone. Nothing leaves in its place that everybody can read.
            throw new RequestRefusedException(ProblemCodes.KeyLocked);
        }

        var staging = $"{path}.new";
        try
        {
            string? bcc;
            await using (var target = ComposeFiles.Create(staging))
            {
                bcc = (await builder.BuildAsync(account, draft, item.InternetMessageId, clock.GetUtcNow(), target, CancellationToken.None)).BccHeader;
                await target.FlushAsync();
            }

            item = item with { BccHeader = bcc };
            await StoreAsync(account, item, SendStates.Running);

            // Once it is there under its name it is never built again: every attempt sends the same bytes.
            File.Move(staging, path, overwrite: true);
            return item;
        }
        finally
        {
            ComposeFiles.Delete(staging);
        }
    }

    /// <summary>The message is out. What follows makes it visible and repeats safely; nothing here can turn the send into a failure.</summary>
    private async Task CompleteAsync(AccountScope account, SendOperationDto item)
    {
        var scope = new PrincipalScope(account.PrincipalId);
        var path = files.PathOfMessage(item.Id);
        if (item.PartOf is not null)
        {
            // The message itself has done everything else before.
            await StoreAsync(account, item with { State = SendStates.Done, Stage = null, NextAttemptAt = null, FinishedAt = clock.GetUtcNow() }, SendStates.Running, SendStates.Scheduled, SendStates.Waiting);
            ComposeFiles.Delete(path);
            return;
        }

        var draft = await drafts.FindAsync(scope, item.DraftId, CancellationToken.None);
        try
        {
            await engine.RunAsync(account, JobPriority.Delivery, async (store, services) =>
            {
                if (!await SavesByItselfAsync(account))
                {
                    await copies.StoreAsync(store, services, account, item);
                }

                var repository = services.GetRequiredService<IMessageRepository>();
                if (draft?.SourceId is { } source && await repository.ListTargetsAsync(scope, [source], CancellationToken.None) is [var target])
                {
                    await MarkSourceAsync(store, target, draft.Mode == "forward" ? new(IsForwarded: true) : new(IsAnswered: true));
                }

                MessageId[] attached = [.. draft?.Attachments.Where(file => file.SourcePart == DraftAttachmentDto.WholeMessage).Select(file => file.SourceId).OfType<MessageId>() ?? []];
                foreach (var forwarded in attached.Length == 0 ? [] : await repository.ListTargetsAsync(scope, attached, CancellationToken.None))
                {
                    await MarkSourceAsync(store, forwarded, new(IsForwarded: true));
                }

                return true;
            }, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or DbException))
        {
            if (exception is BackEndUnavailableException or CredentialRefusedException or FolderChangedException or IOException && clock.GetUtcNow() < item.Deadline)
            {
                await StoreAsync(account, item with { State = SendStates.Waiting, NextAttemptAt = clock.GetUtcNow() + PauseAfter(item.Attempts), Attempts = item.Attempts + 1 },
                    SendStates.Running, SendStates.Scheduled, SendStates.Waiting);
                return;
            }

            LogCopy(item.Id, exception.Message);
            item = item with { Warnings = [OutboxWarnings.SentCopyNotSaved] };
        }

        var held = await outbox.ListHeldAsync(scope, item.Id, CancellationToken.None);
        await using (var transaction = await unitOfWork.BeginAsync(CancellationToken.None))
        {
            var now = clock.GetUtcNow();
            await changes.AdvanceAsync(account, StateTypes.Outbox, CancellationToken.None);
            await changes.AdvanceAsync(account, StateTypes.Draft, CancellationToken.None);
            await outbox.UpdateAsync(account, item with { State = SendStates.Done, Stage = null, NextAttemptAt = null, FinishedAt = now },
                [SendStates.Running, SendStates.Scheduled, SendStates.Waiting], CancellationToken.None);
            foreach (var copy in held)
            {
                await outbox.UpdateAsync(account, copy with { NotBefore = now, NextAttemptAt = now, Deadline = now + (item.Deadline - item.NotBefore) }, [SendStates.Scheduled], CancellationToken.None);
            }

            await drafts.DeleteAsync(account, item.DraftId, CancellationToken.None);
            if (draft is not null)
            {
                await RememberAsync(account, scope, draft);
            }

            await transaction.CommitAsync(CancellationToken.None);
        }

        if (draft is not null)
        {
            copier.Discard(account, draft);
            await MarkElsewhereAsync(account, draft);
        }

        if (item.Warnings.Count == 0)
        {
            ComposeFiles.Delete(path);
        }

        await publisher.PublishAsync(account, [StateTypes.Outbox, StateTypes.Draft, StateTypes.Identity], null, null, CancellationToken.None);
        engine.RequestSync(account);
    }

    /// <summary>
    /// Somebody can answer a message of one account from another. The mark belongs to the first one, which this job does not see.
    /// </summary>
    private async Task MarkElsewhereAsync(AccountScope account, DraftDto draft)
    {
        if (draft.SourceId is not { } source)
        {
            return;
        }

        await using var services = scopes.CreateAsyncScope();
        var scope = new PrincipalScope(account.PrincipalId);
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
        if (await services.ServiceProvider.GetRequiredService<IMessageRepository>().ListTargetsAsync(scope, [source], CancellationToken.None) is not [var target] || target.Account == account)
        {
            return;
        }

        try
        {
            await engine.RunAsync(target.Account, JobPriority.Command, async (store, _) =>
            {
                await MarkSourceAsync(store, target, draft.Mode == "forward" ? new(IsForwarded: true) : new(IsAnswered: true));
                return true;
            }, CancellationToken.None);
            engine.RequestSync(target.Account);
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException)
        {
            LogMark(exception.Message);
        }
    }

    /// <summary>The mark of the message that was answered is worth nothing compared to the message that has left.</summary>
    private async Task MarkSourceAsync(IMailStore store, MessageTargetDto target, MarkChange mark)
    {
        try
        {
            await store.ChangeMarksAsync(new(target.Path, target.UidValidity, [target.Uid]), mark, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // It may have been moved, or it lies in a folder of somebody else that can only be read.
            LogMark(exception.Message);
        }
    }

    private async Task RememberAsync(AccountScope account, PrincipalScope scope, DraftDto draft)
    {
        var now = clock.GetUtcNow();
        await people.NoteUsedAsync(scope, [.. draft.To.Concat(draft.Cc).Concat(draft.Bcc)], now, CancellationToken.None);
        if (await IsOwnAddressAsync(account, draft.From.Address))
        {
            // The own address needs no memory. It is always there.
            return;
        }

        var known = await identities.ListAsync(scope, CancellationToken.None);
        var existing = known.FirstOrDefault(identity => identity.AccountId == account.AccountId && identity.Address.Equals(draft.From.Address, StringComparison.OrdinalIgnoreCase));
        await identities.PutAsync(account, existing is null
            ? new(Guid.CreateVersion7(), account.AccountId, draft.From.Address, draft.From.Name, null, "remembered", IsDefault: false, null, null, now, Verification: SenderVerifications.Confirmed)
            : existing with { LastUsedAt = now, Verification = SenderVerifications.Confirmed, DisplayName = existing.Origin == "remembered" ? draft.From.Name ?? existing.DisplayName : existing.DisplayName }, CancellationToken.None);
    }

    /// <summary>The settings say then that this sender does not work any more.</summary>
    private async Task NoteRefusalAsync(AccountScope account, string address)
    {
        if ((await identities.ListAsync(new(account.PrincipalId), CancellationToken.None)).FirstOrDefault(identity => identity.AccountId == account.AccountId && identity.Origin != "system"
            && identity.Address.Equals(address, StringComparison.OrdinalIgnoreCase)) is { } refused)
        {
            await identities.PutAsync(account, refused with { Verification = SenderVerifications.Denied }, CancellationToken.None);
        }
    }

    private async Task<bool> IsOwnAddressAsync(AccountScope account, string address) => (await accounts.ListAsync(new(account.PrincipalId), CancellationToken.None))
        .Any(own => own.Id == account.AccountId && own.Address.Equals(address, StringComparison.OrdinalIgnoreCase));

    private async Task<bool> SavesByItselfAsync(AccountScope account) => (await accounts.ListAsync(new(account.PrincipalId), CancellationToken.None))
        .Any(own => own.Id == account.AccountId && servers.Find(own.BackEndId) is { SavesSentCopies: true });

    private static TimeSpan PauseAfter(int attempts) => Pauses[Math.Clamp(attempts - 1, 0, Pauses.Length - 1)];

    private Task<bool> PostponeAsync(AccountScope account, SendOperationDto item, string problem, string? detail) => StoreAsync(account,
        item with { State = SendStates.Waiting, Stage = null, NextAttemptAt = clock.GetUtcNow() + PauseAfter(item.Attempts), Problem = problem, Detail = detail }, SendStates.Running);

    /// <summary>Nobody has received anything. The person gets the draft back with the reason.</summary>
    private async Task FailAsync(AccountScope account, SendOperationDto item, string problem, string? detail)
    {
        var held = await outbox.ListHeldAsync(new(account.PrincipalId), item.Id, CancellationToken.None);
        await using (var transaction = await unitOfWork.BeginAsync(CancellationToken.None))
        {
            await changes.AdvanceAsync(account, StateTypes.Outbox, CancellationToken.None);
            var change = await changes.AdvanceAsync(account, StateTypes.Draft, CancellationToken.None);
            await outbox.UpdateAsync(account, item with { State = SendStates.Failed, Stage = null, NextAttemptAt = null, Problem = problem, Detail = detail, FinishedAt = clock.GetUtcNow() },
                [SendStates.Scheduled, SendStates.Running, SendStates.Waiting], CancellationToken.None);
            foreach (var copy in held)
            {
                await outbox.UpdateAsync(account, copy with { State = SendStates.Canceled, FinishedAt = clock.GetUtcNow() }, [SendStates.Scheduled], CancellationToken.None);
            }

            if (await drafts.FindAsync(new(account.PrincipalId), item.DraftId, CancellationToken.None) is { } draft && draft.LockedBy == item.Id)
            {
                await drafts.UpdateAsync(account, draft with { LockedBy = null, UpdatedAt = clock.GetUtcNow() }, draft.Revision, expectedLock: item.Id, change, CancellationToken.None);
            }

            await transaction.CommitAsync(CancellationToken.None);
        }

        files.DeleteMessages([item, .. held]);
        await publisher.PublishAsync(account, [StateTypes.Outbox, StateTypes.Draft], null, null, CancellationToken.None);
    }

    private async Task<bool> StoreAsync(AccountScope account, SendOperationDto item, params string[] expected)
    {
        await using (var transaction = await unitOfWork.BeginAsync(CancellationToken.None))
        {
            await changes.AdvanceAsync(account, StateTypes.Outbox, CancellationToken.None);
            if (!await outbox.UpdateAsync(account, item, expected, CancellationToken.None))
            {
                return false;
            }

            await transaction.CommitAsync(CancellationToken.None);
        }

        await publisher.PublishAsync(account, [StateTypes.Outbox], null, null, CancellationToken.None);
        return true;
    }

    [LoggerMessage(770, LogLevel.Information, "Message {OperationId}: {Outcome}.", EventName = "SubmissionResult")]
    private partial void LogResult(Guid operationId, SubmissionOutcome outcome);

    [LoggerMessage(772, LogLevel.Information, "The answered message could not be marked: {Reason}")]
    private partial void LogMark(string reason);

    [LoggerMessage(771, LogLevel.Warning, "The copy of message {OperationId} could not be stored: {Reason}")]
    private partial void LogCopy(Guid operationId, string reason);
}

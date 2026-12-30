using System.Security.Cryptography;
using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Keys;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Compose;

internal sealed class OutboxService(
    IDraftRepository drafts, IOutboxRepository outbox, ISenderService senders, MessageLimit limit, IUnitOfWork unitOfWork, IChangeScopeRepository changes, ChangePublisher publisher,
    OutboxWorker worker, ComposeFiles files, SentCopies copies, IMailboxEngine engine, IAuditRepository audit, MessageBuilder builder, MessageSealer sealer, IAccountRepository accounts,
    TimeProvider clock) : IOutboxService
{
    private const int MaxRecipients = 500;

    /// <summary>The outbox lies readable in the store, so it knows no more of a hidden subject than everybody else.</summary>
    private const string HiddenSubject = "[...]";
    private static readonly TimeSpan Patience = TimeSpan.FromHours(24);
    private static readonly TimeSpan ShownFor = TimeSpan.FromDays(1);

    /// <summary>What went wrong stays in sight for as long as something can be done about it.</summary>
    private static readonly TimeSpan TroubleShownFor = TimeSpan.FromDays(7);
    private static readonly TimeSpan FurthestDate = TimeSpan.FromDays(365);

    public async Task<OutboxItem?> SendAsync(PrincipalScope scope, Guid draftId, SendRequest request, CancellationToken cancellationToken)
    {
        var draft = await drafts.FindAsync(scope, draftId, cancellationToken) ?? throw new ResourceNotFoundException("draft");
        if (draft.LockedBy is { } operation)
        {
            // Asked once more after a lost answer.
            return await outbox.FindAsync(scope, operation, cancellationToken) is { } running ? ToItem(running) : throw new RequestRefusedException(ProblemCodes.DraftLocked);
        }

        if (request.Etag != $"\"{draft.Revision}\"")
        {
            return null;
        }

        string[] recipients = [.. draft.To.Concat(draft.Cc).Concat(draft.Bcc).Select(address => address.Address).Distinct(StringComparer.OrdinalIgnoreCase)];
        if (recipients.Length == 0)
        {
            throw new RequestRefusedException(ProblemCodes.NoRecipients);
        }

        if (recipients.Length > MaxRecipients || recipients.FirstOrDefault(address => !AddressPattern.IsAddress(address)) is not null)
        {
            throw new RequestRefusedException(recipients.Length > MaxRecipients ? ProblemCodes.TooManyRecipients : ProblemCodes.RecipientRefused,
                recipients.FirstOrDefault(address => !AddressPattern.IsAddress(address)));
        }

        if (await FindLimitAsync(scope, draft.AccountId, cancellationToken) is { } most && MessageSize.Of(draft.Html, draft.Attachments.Select(attachment => attachment.Size)) > most)
        {
            throw new RequestRefusedException(ProblemCodes.MessageTooLarge);
        }

        if (await senders.CheckAsync(scope, draft.AccountId.Value, draft.From.Address, canAsk: false, cancellationToken) is { Verdict: "denied" } verdict)
        {
            await using (var refusal = await unitOfWork.BeginAsync(cancellationToken))
            {
                audit.Add(new(clock.GetUtcNow(), AuditEvents.SendBlocked, draft.From.Address, scope.PrincipalId, draft.AccountId, Detail: verdict.Reason));
                await refusal.CommitAsync(cancellationToken);
            }

            throw new RequestRefusedException(ProblemCodes.SenderNotGranted, verdict.Detail);
        }

        var seal = await sealer.PrepareAsync(scope, draft, cancellationToken);
        var now = clock.GetUtcNow();
        var notBefore = request.SendAt is { } later && later > now ? (later < now + FurthestDate ? later.ToUniversalTime() : now + FurthestDate) : now.AddSeconds(request.UndoSeconds);
        var domain = draft.From.Address[(draft.From.Address.LastIndexOf('@') + 1)..].ToLowerInvariant();
        var subject = seal is { Options: { Recipients.Count: > 0, HidesSubject: true } } ? HiddenSubject : draft.Subject;
        var item = new SendOperationDto(Guid.CreateVersion7(), draft.AccountId, draft.Id, SendStates.Scheduled, Stage: null, draft.From.Address, subject, seal?.Recipients ?? recipients,
            $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}@{domain}", notBefore, Deadline: notBefore + Patience, NextAttemptAt: notBefore,
            Attempts: 0, DataStartedAt: null, BccHeader: null, Problem: null, Detail: null, Warnings: [], CreatedAt: now, FinishedAt: null);
        IReadOnlyList<SendOperationDto> held = [.. (seal?.Hidden ?? []).Select(copy => item with { Id = Guid.CreateVersion7(), Recipients = [copy.Address], NextAttemptAt = null, PartOf = item.Id })];
        var account = new AccountScope(scope.PrincipalId, draft.AccountId);
        var isLocked = false;
        try
        {
            item = seal is null ? item : item with { BccHeader = await WriteSealedAsync(account, draft, item, held, seal, cancellationToken) };
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
            await changes.AdvanceAsync(account, StateTypes.Outbox, cancellationToken);
            var change = await changes.AdvanceAsync(account, StateTypes.Draft, cancellationToken);
            isLocked = await drafts.UpdateAsync(account, draft with { LockedBy = item.Id }, draft.Revision, expectedLock: null, change, cancellationToken);
            if (isLocked)
            {
                outbox.Add(account, item);
                foreach (var copy in held)
                {
                    outbox.Add(account, copy);
                }

                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch
        {
            isLocked = false;
            throw;
        }
        finally
        {
            if (!isLocked)
            {
                files.DeleteMessages([item, .. held]);
            }
        }

        if (!isLocked)
        {
            // Asked for twice at the same moment, for example in two tabs. Both get the one that is on its way.
            return await drafts.FindAsync(scope, draftId, cancellationToken) is { LockedBy: { } other } && await outbox.FindAsync(scope, other, cancellationToken) is { } first ? ToItem(first) : null;
        }

        await PublishAsync(account, cancellationToken);
        worker.Wake();
        return ToItem(item);
    }

    /// <summary>
    /// Builds the message while the person is here, because only their session has the key. The worker sends exactly this file and never
    /// makes another one.
    /// </summary>
    /// <returns>The header with the hidden recipients, for the copy.</returns>
    private async Task<string?> WriteSealedAsync(AccountScope account, DraftDto draft, SendOperationDto item, IReadOnlyList<SendOperationDto> held, SealPlan seal, CancellationToken cancellationToken)
    {
        // The readable form stays in memory.
        using var clear = new MemoryStream();
        var composed = await builder.BuildAsync(account, draft, item.InternetMessageId, item.NotBefore, clear, cancellationToken);
        var most = await FindLimitAsync(new(account.PrincipalId), account.AccountId, cancellationToken);
        foreach (var (operation, options) in held.Zip(seal.Hidden, (copy, hidden) => (copy, hidden.Options)).Prepend((item, seal.Options)))
        {
            await using var target = ComposeFiles.Create(files.PathOfMessage(operation.Id));
            await sealer.SealAsync(clear, options, target, cancellationToken);
            await target.FlushAsync(cancellationToken);
            if (target.Length > most)
            {
                throw new RequestRefusedException(ProblemCodes.MessageTooLarge);
            }
        }

        return composed.BccHeader;
    }

    private async Task<long?> FindLimitAsync(PrincipalScope scope, AccountId account, CancellationToken cancellationToken) =>
        await limit.FindAsync((await accounts.ListAsync(scope, cancellationToken)).First(item => item.Id == account).BackEndId, cancellationToken);

    public async Task<IReadOnlyList<OutboxItem>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        [.. (await outbox.ListAsync(scope, clock.GetUtcNow() - TroubleShownFor, cancellationToken))
            .Where(item => !item.IsHeld).Where(item => item.FinishedAt is not { } end || end > clock.GetUtcNow() - ShownFor || item.State == SendStates.Failed || item.Warnings.Count != 0).Select(ToItem)];

    public async Task<OutboxItem> CancelAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var item = await outbox.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("outbox item");
        return item.State == SendStates.Canceled ? ToItem(item) : await ReturnAsync(scope, item, [SendStates.Scheduled, SendStates.Waiting], cancellationToken);
    }

    public async Task<OutboxItem> ResolveAsync(PrincipalScope scope, Guid id, string decision, CancellationToken cancellationToken)
    {
        var item = await outbox.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("outbox item");
        if (decision == "returnToDraft")
        {
            return await ReturnAsync(scope, item, [SendStates.Unknown], cancellationToken);
        }

        var now = clock.GetUtcNow();
        var changed = item with
        {
            State = SendStates.Scheduled,
            Stage = decision == "sendAgain" ? null : SendStages.Submitted,
            DataStartedAt = null,
            NextAttemptAt = now,
            Deadline = now + Patience
        };
        var account = new AccountScope(scope.PrincipalId, item.AccountId);
        await StoreAsync(account, async () =>
        {
            audit.Add(new(now, AuditEvents.SendResolved, decision, scope.PrincipalId, item.AccountId, Detail: item.InternetMessageId));
            return await outbox.UpdateAsync(account, changed, [SendStates.Unknown], cancellationToken) ? true : throw new RequestRefusedException(ProblemCodes.TooLate);
        }, cancellationToken);
        worker.Wake();
        return ToItem(changed);
    }

    public async Task<OutboxItem> RescheduleAsync(PrincipalScope scope, Guid id, DateTimeOffset? sendAt, CancellationToken cancellationToken)
    {
        var item = await outbox.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("outbox item");
        var now = clock.GetUtcNow();
        var time = sendAt is { } later && later > now ? (later < now + FurthestDate ? later.ToUniversalTime() : now + FurthestDate) : now;
        var changed = item with { State = SendStates.Scheduled, NotBefore = time, NextAttemptAt = time, Deadline = time + Patience };
        var account = new AccountScope(scope.PrincipalId, item.AccountId);
        if (item is { Stage: null, State: SendStates.Scheduled or SendStates.Waiting })
        {
            foreach (var operation in (await outbox.ListHeldAsync(scope, id, cancellationToken)).Append(item))
            {
                await files.RedateAsync(files.PathOfMessage(operation.Id), time, cancellationToken);
            }
        }

        await StoreAsync(account, async () => item.Stage != SendStages.Submitted && await outbox.UpdateAsync(account, changed, [SendStates.Scheduled, SendStates.Waiting], cancellationToken)
            ? true : throw new RequestRefusedException(ProblemCodes.TooLate), cancellationToken);
        worker.Wake();
        return ToItem(changed);
    }

    public async Task<OutboxItem> StoreSentCopyAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var item = await outbox.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("outbox item");
        if (!item.Warnings.Contains(OutboxWarnings.SentCopyNotSaved))
        {
            return ToItem(item);
        }

        if (!File.Exists(files.PathOfMessage(id)))
        {
            throw new ResourceNotFoundException("message");
        }

        var account = new AccountScope(scope.PrincipalId, item.AccountId);
        await engine.RunAsync(account, JobPriority.Command, async (store, services) =>
        {
            await copies.StoreAsync(store, services, account, item);
            return true;
        }, cancellationToken);
        var stored = item with { Warnings = [.. item.Warnings.Where(warning => warning != OutboxWarnings.SentCopyNotSaved)] };
        await StoreAsync(account, () => outbox.UpdateAsync(account, stored, [SendStates.Done], CancellationToken.None), CancellationToken.None);
        ComposeFiles.Delete(files.PathOfMessage(id));
        engine.RequestSync(account);
        return ToItem(stored);
    }

    public async Task<MessageFile> OpenMessageAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        if (await outbox.FindAsync(scope, id, cancellationToken) is not { } item || !HasMessage(item))
        {
            throw new ResourceNotFoundException("message");
        }

        return new(await copies.OpenAsync(item), FileNames.Clean($"{(item.Subject.Length == 0 ? "message" : item.Subject)}.eml"));
    }

    private bool HasMessage(SendOperationDto item) => (item.State == SendStates.Unknown || item.Warnings.Count != 0) && File.Exists(files.PathOfMessage(item.Id));

    private OutboxItem ToItem(SendOperationDto item) => new(item.Id, item.AccountId.Value, item.DraftId, item.State,
        item.State is SendStates.Scheduled or SendStates.Waiting ? item.NextAttemptAt : null, item.Subject, item.FromAddress, item.Recipients,
        IsCancellable: item.State is SendStates.Scheduled or SendStates.Waiting && item.Stage != SendStages.Submitted, item.Problem, item.Detail, item.Warnings, item.CreatedAt, item.FinishedAt,
        HasMessage(item), IsHiddenCopy: item.PartOf is not null);

    /// <summary>Ends the operation and gives the draft back.</summary>
    private async Task<OutboxItem> ReturnAsync(PrincipalScope scope, SendOperationDto item, string[] expected, CancellationToken cancellationToken)
    {
        var account = new AccountScope(scope.PrincipalId, item.AccountId);
        var ended = item with { State = SendStates.Canceled, Stage = null, NextAttemptAt = null, FinishedAt = clock.GetUtcNow() };
        var held = await outbox.ListHeldAsync(scope, item.Id, cancellationToken);
        await StoreAsync(account, async () =>
        {
            if (item.Stage == SendStages.Submitted || !await outbox.UpdateAsync(account, ended, expected, cancellationToken))
            {
                throw new RequestRefusedException(ProblemCodes.TooLate);
            }

            foreach (var copy in held)
            {
                await outbox.UpdateAsync(account, copy with { State = SendStates.Canceled, FinishedAt = ended.FinishedAt }, [SendStates.Scheduled], cancellationToken);
            }

            if (await drafts.FindAsync(scope, item.DraftId, cancellationToken) is { } draft && draft.LockedBy == item.Id)
            {
                await drafts.UpdateAsync(account, draft with { LockedBy = null, UpdatedAt = clock.GetUtcNow() }, draft.Revision, expectedLock: item.Id,
                    await changes.AdvanceAsync(account, StateTypes.Draft, cancellationToken), cancellationToken);
            }

            return true;
        }, cancellationToken);
        files.DeleteMessages([item, .. held]);
        return ToItem(ended);
    }

    private async Task StoreAsync(AccountScope account, Func<Task<bool>> work, CancellationToken cancellationToken)
    {
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            await changes.AdvanceAsync(account, StateTypes.Outbox, cancellationToken);
            await work();
            await transaction.CommitAsync(cancellationToken);
        }

        await PublishAsync(account, cancellationToken);
    }

    private Task PublishAsync(AccountScope account, CancellationToken cancellationToken) => publisher.PublishAsync(account, [StateTypes.Outbox, StateTypes.Draft], null, null, cancellationToken);
}

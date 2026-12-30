using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Keys;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Compose;

/// <summary>
/// Keeps a copy of every draft in the mailbox, so that other devices and programs see it (architecture/04, section 10.4). The
/// copy carries a mark by which cowlook recognises it.
/// </summary>
internal sealed class DraftCopier(IMailboxEngine engine, IServiceScopeFactory scopes, ComposeFiles files, TimeProvider clock)
{
    public async Task StoreAsync(AccountScope account, Guid id, CancellationToken cancellationToken)
    {
        DraftDto draft;
        await using (var services = Open(account))
        {
            if (await services.ServiceProvider.GetRequiredService<IDraftRepository>().FindAsync(new(account.PrincipalId), id, cancellationToken) is not { LockedBy: null } found
                || found.Copy?.Revision == found.Revision)
            {
                return;
            }

            draft = found;
        }

        // Outside of the work of the account: parts of a forwarded message may have to be fetched, and that is work of the account as well.
        if (await BuildAsync(account, draft, cancellationToken) is not { } built)
        {
            return;
        }

        await using var message = built;
        await engine.RunAsync(account, JobPriority.Command, async (store, services) =>
        {
            var folder = (await services.GetRequiredService<IFolderRepository>().ListAsync(new(account.PrincipalId), [account.AccountId], cancellationToken)).FirstOrDefault(folder => folder.Role == FolderRoles.Drafts);
            if (folder is null)
            {
                return false;
            }

            var place = await store.AppendAsync(folder.Path, message, isDraft: true, clock.GetUtcNow(), cancellationToken);
            var copy = place is { UidValidity: { } validity, Uid: { } uid } ? new DraftCopyDto(folder.Path, validity, uid, draft.Revision) : null;
            bool isKnown;
            DraftCopyDto? before;
            await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(CancellationToken.None))
            {
                var change = await services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(account, StateTypes.Draft, CancellationToken.None);

                // If somebody has gone on writing meanwhile, the next round takes this one's place.
                (isKnown, before) = await services.GetRequiredService<IDraftRepository>().SetCopyAsync(account, id, copy, change, CancellationToken.None);
                await transaction.CommitAsync(CancellationToken.None);
            }

            // Only now the old one goes, or the new one if the draft has been sent or thrown away in the meantime. So there is always one copy.
            if ((isKnown ? before : copy) is { } obsolete)
            {
                await TryDeleteAsync(store, obsolete, CancellationToken.None);
            }

            engine.RequestSync(account);
            return true;
        }, cancellationToken);
    }

    /// <summary>Removes files and copy of a draft that is gone. Nobody waits for it.</summary>
    public void Discard(AccountScope account, DraftDto draft)
    {
        DeleteFiles(draft);

        if (draft.Copy is { } copy)
        {
            _ = DeleteAsync(account, copy);
        }
    }

    public void DeleteFiles(DraftDto draft)
    {
        foreach (var attachment in draft.Attachments.Where(attachment => attachment.SourceId is null))
        {
            ComposeFiles.Delete(files.PathOfAttachment(draft.AccountId, attachment.Id));
        }
    }

    private static async Task TryDeleteAsync(IMailStore store, DraftCopyDto copy, CancellationToken cancellationToken)
    {
        try
        {
            await store.DeleteAsync(new(copy.Path, copy.UidValidity, [copy.Uid]), cancellationToken);
        }
        catch (FolderChangedException)
        {
            // The folder is numbered anew. The old copy shows up as an ordinary draft, which is better than deleting something else.
        }
    }

    private async Task DeleteAsync(AccountScope account, DraftCopyDto copy)
    {
        try
        {
            await engine.RunAsync(account, JobPriority.Command, async (store, _) =>
            {
                await TryDeleteAsync(store, copy, CancellationToken.None);
                engine.RequestSync(account);
                return true;
            }, CancellationToken.None);
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException)
        {
            // The copy stays in the Drafts folder, where the person can delete it.
        }
    }

    private AsyncServiceScope Open(AccountScope account)
    {
        var services = scopes.CreateAsyncScope();
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
        return services;
    }

    /// <returns>
    /// Null if there must be no copy: the message will be encrypted, and there is no key with which its writer could read the copy again.
    /// </returns>
    private async Task<Stream?> BuildAsync(AccountScope account, DraftDto draft, CancellationToken cancellationToken)
    {
        await using var services = Open(account);
        var sealer = services.ServiceProvider.GetRequiredService<MessageSealer>();
        var seal = draft.Encrypts ? await sealer.PrepareForSelfAsync(new PrincipalScope(account.PrincipalId), draft, cancellationToken) : null;
        if (draft.Encrypts && seal is null)
        {
            return null;
        }

        await using Stream message = draft.Encrypts ? new MemoryStream() : files.CreateTemporary();
        var domain = draft.From.Address[(draft.From.Address.LastIndexOf('@') + 1)..];
        var composed = await services.ServiceProvider.GetRequiredService<MessageBuilder>().BuildAsync(
            account, draft, $"{draft.Id:N}.{draft.Revision}@{domain}", clock.GetUtcNow(), message, cancellationToken);
        var target = files.CreateTemporary();
        try
        {
            // Hidden recipients are named here, so that nobody loses them who goes on writing with another program.
            await target.WriteAsync(Encoding.UTF8.GetBytes($"X-Cowlook-Draft: {draft.Id:N}.{draft.Revision}\r\n{composed.BccHeader}"), cancellationToken);
            if (seal is null)
            {
                message.Position = 0;
                await message.CopyToAsync(target, cancellationToken);
            }
            else
            {
                await sealer.SealAsync(message, seal, target, cancellationToken);
            }

            target.Position = 0;
            return target;
        }
        catch
        {
            await target.DisposeAsync();
            throw;
        }
    }
}

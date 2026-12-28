using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Compose;

/// <summary>
/// Keeps a copy of every draft in the mailbox, so that other devices and programs see it (architecture/04, section 10.4). The
/// copy carries a mark by which cowlook recognises it.
/// </summary>
internal sealed class DraftCopier(IMailboxEngine engine, IServiceScopeFactory scopes, ComposeFiles files, TimeProvider clock)
{
    public Task StoreAsync(AccountScope account, Guid id, CancellationToken cancellationToken) =>
        engine.RunAsync(account, JobPriority.Command, async (store, services) =>
        {
            var drafts = services.GetRequiredService<IDraftRepository>();
            var scope = new PrincipalScope(account.PrincipalId);
            if (await drafts.FindAsync(scope, id, cancellationToken) is not { LockedBy: null } draft || draft.Copy?.Revision == draft.Revision)
            {
                return true;
            }

            var folder = (await services.GetRequiredService<IFolderRepository>().ListAsync(scope, [account.AccountId], cancellationToken)).FirstOrDefault(folder => folder.Role == FolderRoles.Drafts);
            if (folder is null)
            {
                return false;
            }

            // Built outside of this connection, because forwarded parts may have to be fetched over it.
            await using var message = await BuildAsync(account, draft, cancellationToken);
            var place = await store.AppendAsync(folder.Path, message, isDraft: true, clock.GetUtcNow(), cancellationToken);
            if (draft.Copy is { } old && old.Path == folder.Path)
            {
                await TryDeleteAsync(store, old, cancellationToken);
            }

            await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
            {
                var change = await services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(account, StateTypes.Draft, cancellationToken);
                var copy = place is { UidValidity: { } validity, Uid: { } uid } ? new DraftCopyDto(folder.Path, validity, uid, draft.Revision) : null;

                // If somebody has gone on writing meanwhile, the next round stores that.
                await drafts.UpdateAsync(account, draft with { Copy = copy }, draft.Revision, change, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            engine.RequestSync(account);
            return true;
        }, cancellationToken);

    /// <summary>Removes files and copy of a draft that is gone. Nobody waits for it.</summary>
    public void Discard(AccountScope account, DraftDto draft)
    {
        foreach (var attachment in draft.Attachments.Where(attachment => attachment.SourceId is null))
        {
            ComposeFiles.Delete(files.PathOfAttachment(draft.AccountId, attachment.Id));
        }

        if (draft.Copy is { } copy)
        {
            _ = DeleteAsync(account, copy);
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

    private async Task<Stream> BuildAsync(AccountScope account, DraftDto draft, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
        var target = files.CreateTemporary();
        try
        {
            await target.WriteAsync(Encoding.ASCII.GetBytes($"X-Cowlook-Draft: {draft.Id:N}.{draft.Revision}\r\n"), cancellationToken);
            var domain = draft.From.Address[(draft.From.Address.LastIndexOf('@') + 1)..];
            await services.ServiceProvider.GetRequiredService<MessageBuilder>().BuildAsync(
                account, draft, $"{draft.Id:N}.{draft.Revision}@{domain}", clock.GetUtcNow(), target, cancellationToken);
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

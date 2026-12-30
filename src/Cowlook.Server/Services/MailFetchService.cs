using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

internal sealed class MailFetchService(OwnMailbox mailbox, IBroker broker) : IMailFetchService
{
    public async Task<MailFetchList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var (_, grantId) = await mailbox.FindAsync(scope, accountId, _ => true, cancellationToken);
        return await OwnMailbox.AskAsync(() => broker.ListFetchesAsync(grantId, cancellationToken));
    }

    public async Task<MailFetchList> AddAsync(PrincipalScope scope, Guid accountId, MailFetchRequest request, CancellationToken cancellationToken)
    {
        request = request with { UserName = request.UserName.Trim() };
        var (account, grantId) = await mailbox.FindAsync(scope, accountId, _ => true, cancellationToken);
        if (!await OwnMailbox.AskAsync(() => broker.AddFetchAsync(grantId, request, cancellationToken)))
        {
            throw new RequestRefusedException(ProblemCodes.AlreadyExists, "This mail is fetched already, there are too many, or the server is not released for this mailbox.");
        }

        await mailbox.NoteAsync(account, AuditEvents.MailFetchAdded, $"{request.UserName} of source {request.SourceId}");
        return await ListAsync(scope, accountId, cancellationToken);
    }

    public async Task<MailFetchList> ChangeAsync(PrincipalScope scope, Guid accountId, int id, MailFetchPatch patch, CancellationToken cancellationToken)
    {
        var (_, grantId) = await mailbox.FindAsync(scope, accountId, _ => true, cancellationToken);
        return await OwnMailbox.AskAsync(() => broker.ChangeFetchAsync(grantId, id, patch, cancellationToken))
            ? await ListAsync(scope, accountId, cancellationToken) : throw new ResourceNotFoundException("mail fetch");
    }

    public async Task<MailFetchList> DeleteAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken)
    {
        var (account, grantId) = await mailbox.FindAsync(scope, accountId, _ => true, cancellationToken);
        if (await OwnMailbox.AskAsync(() => broker.DeleteFetchAsync(grantId, id, cancellationToken)))
        {
            await mailbox.NoteAsync(account, AuditEvents.MailFetchDeleted, $"{id}");
        }

        return await ListAsync(scope, accountId, cancellationToken);
    }
}

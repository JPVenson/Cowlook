using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

internal sealed class FolderOrderService(
    IFolderRepository folders, IAccountRepository accounts, IUnitOfWork unitOfWork, IChangeScopeRepository changes, ChangePublisher publisher) : IFolderOrderService
{
    public async Task ArrangeAsync(PrincipalScope scope, FolderArrangeRequest request, CancellationToken cancellationToken)
    {
        AccountId[] owned = [.. (await accounts.ListAsync(scope, cancellationToken)).Select(account => account.Id)];
        var known = (await folders.ListAsync(scope, owned, cancellationToken)).Where(folder => folder is { Role: null, IsShared: false }).ToDictionary(folder => folder.Id.Value);
        var arranged = request.FolderIds.Distinct().Where(known.ContainsKey).Select(id => known[id]).ToList();
        if (arranged.Count == 0)
        {
            throw new ResourceNotFoundException("folder");
        }

        foreach (var group in arranged.GroupBy(folder => folder.AccountId))
        {
            var account = new AccountScope(scope.PrincipalId, group.Key);
            await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
            {
                var change = await changes.AdvanceAsync(account, StateTypes.Folder, cancellationToken);
                await folders.SetOrderAsync(account, [.. group.Select(folder => folder.Id)], !request.IsByName, change, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            await publisher.PublishAsync(account, [StateTypes.Folder], null, null, cancellationToken);
        }
    }
}

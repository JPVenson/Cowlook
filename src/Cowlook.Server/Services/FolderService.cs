using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Rules;

namespace Cowlook.Server.Services;

internal sealed class FolderService(IAccountRepository accounts, IFolderRepository folders) : IFolderService
{
    public async Task<IReadOnlyList<FolderSummary>> ListAsync(
        PrincipalScope scope, IReadOnlyCollection<AccountId> accountIds, CancellationToken cancellationToken)
    {
        var owned = (await accounts.ListAsync(scope, cancellationToken)).Select(account => account.Id).ToHashSet();
        if (!owned.IsSupersetOf(accountIds))
        {
            throw new ResourceNotFoundException("account");
        }

        var rows = await folders.ListAsync(scope, accountIds.Count == 0 ? owned : accountIds, cancellationToken);
        return [.. rows.Select(ToSummary)];
    }

    internal static FolderSummary ToSummary(FolderDto folder) => new(folder.Id.Value, folder.AccountId.Value, folder.Name,
        folder.ParentId?.Value, folder.Role, folder.Total, folder.Unread, folder.IsSelectable, folder.IsShared,
        May(folder, FolderRights.KeepSeen), May(folder, FolderRights.Flag), May(folder, FolderRights.Insert), May(folder, FolderRights.Delete | FolderRights.Expunge), folder.IsPlaced, FilterContextReader.MayDeliver(folder));

    /// <summary>In a folder of somebody else what the owner has allowed, otherwise everything.</summary>
    private static bool May(FolderDto folder, FolderRights rights) => folder.Rights is not { } given || given.HasFlag(rights);
}

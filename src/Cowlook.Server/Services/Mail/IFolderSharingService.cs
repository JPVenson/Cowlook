using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

/// <summary>Mail folders that several people use.</summary>
/// <exception cref="Core.Errors.ResourceNotFoundException">The person has no such folder.</exception>
/// <exception cref="Core.Errors.BackEndRefusedException">The mail server said no.</exception>
public interface IFolderSharingService
{
    Task<FolderShareList> ListAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken);

    Task<FolderShareList> ShareAsync(PrincipalScope scope, Guid folderId, FolderShareRequest request, CancellationToken cancellationToken);

    /// <param name="reach">As the scope of <see cref="FolderShareRequest"/>.</param>
    Task<FolderShareList> UnshareAsync(PrincipalScope scope, Guid folderId, string person, string reach, CancellationToken cancellationToken);
}

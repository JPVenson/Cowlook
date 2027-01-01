using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

public interface IFolderCommandService
{
    Task<FolderSummary> CreateAsync(PrincipalScope scope, FolderCreateRequest request, CancellationToken cancellationToken);

    Task<FolderSummary> ChangeAsync(PrincipalScope scope, Guid id, FolderChangeRequest request, CancellationToken cancellationToken);

    /// <summary>Moves a folder into the trash. A folder that is there already goes for good.</summary>
    /// <param name="parentId">Where the person saw the folder. If it is somewhere else by now, nothing happens (D-121).</param>
    Task DeleteAsync(PrincipalScope scope, Guid id, Guid? parentId, bool isPermanent, CancellationToken cancellationToken);

    /// <summary>Removes every message: for good in trash and junk, into the trash elsewhere.</summary>
    Task<int> EmptyAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    Task<FolderActionResponse> MarkAllReadAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>Makes exactly those messages unread again that were unread before <see cref="MarkAllReadAsync"/>.</summary>
    /// <param name="undoId">From the answer to that.</param>
    Task<int> UndoMarkAllReadAsync(PrincipalScope scope, Guid id, Guid undoId, CancellationToken cancellationToken);
}

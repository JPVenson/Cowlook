using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

/// <summary>All messages of a folder as files in one archive.</summary>
public interface IFolderExportService
{
    /// <exception cref="Core.Errors.ResourceNotFoundException">The folder does not exist, belongs to somebody else or takes no messages.</exception>
    /// <exception cref="Core.Errors.BackEndUnavailableException">Its older messages are not known yet.</exception>
    Task<FolderExport> PrepareAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken);

    /// <summary>Fetches one message after the other and writes them. The rest of the mailbox can be used meanwhile.</summary>
    Task WriteAsync(FolderExport prepared, Stream target, CancellationToken cancellationToken);
}

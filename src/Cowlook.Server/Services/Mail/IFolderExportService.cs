using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

/// <summary>All messages of a folder as files in one archive, for one folder of a person at a time.</summary>
public interface IFolderExportService
{
    /// <exception cref="Core.Errors.ResourceNotFoundException">The folder does not exist, belongs to somebody else or takes no messages.</exception>
    Task<FolderExportCheck> CheckAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken);

    /// <summary>Whoever gets the answer has to write it, because others wait until then.</summary>
    /// <exception cref="Core.Errors.ResourceNotFoundException">The folder does not exist, belongs to somebody else or takes no messages.</exception>
    /// <exception cref="Core.Errors.BackEndUnavailableException">Its older messages are not known yet.</exception>
    /// <exception cref="Core.Errors.RequestRefusedException">Another one is running.</exception>
    Task<FolderExport> PrepareAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken);

    /// <summary>
    /// Fetches one message after the other and writes them. The rest of the mailbox can be used meanwhile. What the mail server does not hand
    /// out is named in a text at the end.
    /// </summary>
    Task WriteAsync(FolderExport prepared, Stream target, CancellationToken cancellationToken);
}

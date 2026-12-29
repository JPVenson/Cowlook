using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

/// <summary>Puts messages of a file into a folder: one message, a ZIP file with messages, or a mailbox in the mbox format.</summary>
public interface IMessageImportService
{
    /// <summary>Goes on for a while and then says where the next request begins. A message that is in the folder already stays alone.</summary>
    /// <exception cref="Core.Errors.ResourceNotFoundException">The folder does not exist, belongs to somebody else or takes no messages.</exception>
    /// <exception cref="Core.Errors.RequestRefusedException">There is no message in the file, or it is too large.</exception>
    Task<ImportResponse> ImportAsync(PrincipalScope scope, Guid folderId, Stream file, int start, CancellationToken cancellationToken);
}

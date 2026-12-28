using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Puts the contacts of a file into an address book.</summary>
public interface IContactImportService
{
    /// <param name="start">Of the answer to the request before. A large file takes several requests with the same file.</param>
    /// <exception cref="ResourceNotFoundException">The address book does not exist or belongs to somebody else.</exception>
    /// <exception cref="GroupwareRefusedException">The address book is read-only, or the file is too large or has no contacts.</exception>
    Task<ImportResponse> ImportAsync(PrincipalScope scope, Guid bookId, Stream file, int start, CancellationToken cancellationToken);
}

using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Passwords of accounts people have added. There is one for each account, or none.</summary>
public interface IAccountCredentialRepository
{
    Task<IReadOnlyList<AccountCredentialDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<AccountCredentialDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken);

    void Add(AccountCredentialDto credential);

    /// <summary>Forgets the password.</summary>
    Task DeleteAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <summary>Notes that the mail server has refused a password.</summary>
    /// <returns>False if the account has another one by now, or if it was noted before.</returns>
    Task<bool> NoteRefusedAsync(AccountScope scope, string grantId, DateTimeOffset now, CancellationToken cancellationToken);
}

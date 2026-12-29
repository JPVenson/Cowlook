using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Passwords of accounts people have added. There is one for each account, or none.</summary>
public interface IAccountCredentialRepository
{
    Task<IReadOnlyList<AccountCredentialDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<AccountCredentialDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken);

    void Add(AccountCredentialDto credential);

    /// <summary>The provider has given another refresh token in place of the one that was just used.</summary>
    /// <returns>False if the person has agreed anew meanwhile, or the account is gone.</returns>
    Task<bool> ReplaceSecretAsync(AccountScope scope, string grantId, byte[] protectedSecret, CancellationToken cancellationToken);

    /// <summary>Forgets the password.</summary>
    Task DeleteAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <summary>Notes that the mail server has refused a password.</summary>
    /// <returns>False if the account has another one by now, or if it was noted before.</returns>
    Task<bool> NoteRefusedAsync(AccountScope scope, string grantId, DateTimeOffset now, CancellationToken cancellationToken);
}

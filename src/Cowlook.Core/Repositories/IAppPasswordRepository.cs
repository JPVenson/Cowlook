using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>The temporary app passwords. There is one row per account, or none.</summary>
public interface IAppPasswordRepository
{
    /// <summary>Lists what the server holds for everybody. For the exchange with the broker only, never for a request.</summary>
    Task<IReadOnlyList<AppPasswordDto>> ListHeldAsync(CancellationToken cancellationToken);

    Task<AppPasswordDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken);

    void Add(AppPasswordDto password);

    /// <returns>Whether there was one.</returns>
    Task<bool> DeleteAsync(AccountScope scope, string grantId, CancellationToken cancellationToken);

    /// <summary>Marks every app password of a person as no longer wanted.</summary>
    /// <param name="atOnce">Forget the passwords now. Otherwise messages on their way may still use them (D-105, D-122).</param>
    Task WithdrawAsync(PrincipalScope scope, bool atOnce, CancellationToken cancellationToken);
}

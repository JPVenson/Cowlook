using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Senders whose remote pictures are always shown (D-112).</summary>
public interface ITrustedSenderRepository
{
    Task<IReadOnlyList<string>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<bool> ContainsAsync(PrincipalScope scope, string address, CancellationToken cancellationToken);

    /// <summary>Adds an address. Adding it twice changes nothing.</summary>
    Task PutAsync(PrincipalScope scope, string address, DateTimeOffset now, CancellationToken cancellationToken);

    Task DeleteAsync(PrincipalScope scope, string address, CancellationToken cancellationToken);

    Task DeleteAllAsync(PrincipalScope scope, CancellationToken cancellationToken);
}

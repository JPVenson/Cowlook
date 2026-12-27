using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

public interface IStateService
{
    /// <summary>What a client compares to learn whether something changed since it asked last.</summary>
    Task<StateVector> GetAsync(PrincipalScope scope, CancellationToken cancellationToken);
}

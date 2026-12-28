using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Rules;

/// <summary>Finds the mail that is already there and a rule applies to. What happens to it is asked for as any other action.</summary>
/// <exception cref="Core.Errors.ResourceNotFoundException">There is no such account, rule or folder.</exception>
/// <exception cref="Core.Errors.BackEndUnavailableException">The mail server did not search in time.</exception>
public interface IRuleMatchService
{
    Task<RuleMatches> FindAsync(PrincipalScope scope, Guid accountId, RuleMatchRequest request, CancellationToken cancellationToken);
}

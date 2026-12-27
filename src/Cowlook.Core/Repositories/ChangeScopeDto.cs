using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="AccountId">Null for the counter of the principal.</param>
/// <param name="Generation">Raised when the cache of the scope is purged.</param>
/// <param name="Changed">State type to the counter value of its last change.</param>
public sealed record ChangeScopeDto(AccountId? AccountId, int Generation, IReadOnlyDictionary<string, long> Changed);

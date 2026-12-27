namespace Cowlook.Contracts;

/// <summary>
/// One opaque token per type and scope. Clients compare tokens for equality only and ignore types they do not know.
/// </summary>
/// <param name="Principal">Tokens by type for what belongs to the person.</param>
/// <param name="Accounts">Tokens by type for each account.</param>
public sealed record StateVector(
    IReadOnlyDictionary<string, string> Principal,
    IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, string>> Accounts);

using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>The password of an account a person has added.</summary>
/// <param name="GrantId">Another one for every password, so that nobody confuses an old refusal with the present one.</param>
/// <param name="RefusedAt">The mail server did not take it. It is not tried again.</param>
public sealed record AccountCredentialDto(AccountScope Account, string GrantId, byte[] ProtectedSecret, DateTimeOffset CreatedAt, DateTimeOffset? RefusedAt = null);

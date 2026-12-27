using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public sealed record SessionDto(
    SessionId Id,
    PrincipalId PrincipalId,
    string Authenticator,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    DateTimeOffset AbsoluteExpiresAt,
    bool IsSharedComputer)
{
    public PrincipalScope Scope => new(PrincipalId);
}

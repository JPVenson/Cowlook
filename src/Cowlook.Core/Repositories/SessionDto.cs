using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="ClientAddress">As seen at sign-in.</param>
/// <param name="EndReason">Null while the session has not ended.</param>
public sealed record SessionDto(
    SessionId Id,
    PrincipalId PrincipalId,
    string Authenticator,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    DateTimeOffset AbsoluteExpiresAt,
    bool IsSharedComputer,
    string? EndReason = null,
    string? ClientAddress = null,
    string? UserAgent = null)
{
    public PrincipalScope Scope => new(PrincipalId);
}

using Cowlook.Core.Identifiers;
using Cowlook.Core.Sessions;

namespace Cowlook.Core.Repositories;

/// <param name="ClientAddress">As seen at sign-in.</param>
/// <param name="EndReason">Null while the session has not ended.</param>
/// <param name="Kind">The browser, as it called itself at sign-in.</param>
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
    BrowserKind? Kind = null)
{
    public PrincipalScope Scope => new(PrincipalId);
}

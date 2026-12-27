namespace Cowlook.Contracts;

public sealed record SessionResponse(
    Guid Id,
    PrincipalSummary Principal,
    string Authenticator,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    int RevalidateSeconds,
    ServerInfo Server,
    SessionFeatures Features,
    SessionLimits Limits,
    UiInfo Ui);

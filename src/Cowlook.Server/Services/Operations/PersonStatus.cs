namespace Cowlook.Server.Services.Operations;

/// <summary>One person for the operator: whether it works, and how much there is. Never what it is.</summary>
/// <param name="Reason">Why the mailbox cannot be reached, or null.</param>
internal sealed record PersonStatus(
    string Address, string? DisplayName, Guid PrincipalId, Guid AccountId, DateTimeOffset CreatedAt, DateTimeOffset? LastSignInAt, DateTimeOffset? LastActivityAt,
    int Sessions, bool HasAccess, int Folders, int Messages, int Drafts, int WaitingSends, int UndecidedSends,
    string Sync, string Connection, string? Reason, DateTimeOffset? Since);

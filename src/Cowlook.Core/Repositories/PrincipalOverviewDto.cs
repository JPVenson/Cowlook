using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>One person as the operator sees them: how much there is, never what it is.</summary>
/// <param name="HasAccess">Whether the server holds an app password for the mailbox.</param>
/// <param name="WaitingSends">Messages that have not left yet.</param>
/// <param name="UndecidedSends">Messages with an unknown fate, which wait for their author.</param>
public sealed record PrincipalOverviewDto(
    AccountScope Account,
    string Address,
    string? DisplayName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSignInAt,
    DateTimeOffset? LastActivityAt,
    int Sessions,
    bool HasAccess,
    int Folders,
    int Messages,
    int Drafts,
    int WaitingSends,
    int UndecidedSends,
    DateTimeOffset? OldestDueSend);

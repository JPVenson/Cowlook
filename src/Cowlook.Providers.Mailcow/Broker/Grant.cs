namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>One app password that the broker has created. The password itself is not part of it.</summary>
/// <param name="EntryName">Name of the entry at mailcow, unique for each grant.</param>
/// <param name="MailboxCreatedAt">Tells a mailbox from another one that was created later under the same address.</param>
/// <param name="PasswordStamp">Changes when the owner's password does. Null where another system keeps it.</param>
/// <param name="EndReason">Why the server has to give it up, or null.</param>
/// <param name="MissingSince">Since when the server no longer names it.</param>
internal sealed record Grant(
    string Id,
    string Mailbox,
    string EntryName,
    GrantState State,
    string MailboxCreatedAt,
    string? PasswordStamp,
    DateTimeOffset LastSignInAt,
    int? EntryId = null,
    string? EndReason = null,
    DateTimeOffset? CheckedAt = null,
    DateTimeOffset? NextAttemptAt = null,
    int Attempts = 0,
    DateTimeOffset? MissingSince = null);

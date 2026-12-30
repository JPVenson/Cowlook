namespace Cowlook.Server.Services;

/// <summary>Names of the lines in the audit log (architecture/03, section 12).</summary>
internal static class AuditEvents
{
    public const string SignedIn = "session.signed-in";
    public const string SignInFailed = "session.sign-in-failed";
    public const string SessionEnded = "session.ended";
    public const string AppPasswordCreated = "app-password.created";
    public const string AppPasswordReleased = "app-password.released";
    public const string AppPasswordEnded = "app-password.ended";

    /// <summary>Somebody has added a mailbox of another server, or changed something about it. The reason is the id of the server.</summary>
    public const string AccountLinked = "account.linked";
    public const string AccountUnlinked = "account.unlinked";
    public const string AccountPasswordChanged = "account.password-changed";
    public const string AccountPasswordRefused = "account.password-refused";

    /// <summary>A message has left from an address that is not the mailbox's own. The reason is the address.</summary>
    public const string SendAccepted = "send.accepted";
    public const string SendUnknown = "send.unknown";
    public const string SendResolved = "send.resolved";

    /// <summary>The mail server did not let somebody use a sender.</summary>
    public const string SendDenied = "send.denied";

    /// <summary>cowlook did not let somebody use a sender.</summary>
    public const string SendBlocked = "send.blocked";

    /// <summary>Mail is sent on to somebody new.</summary>
    public const string RedirectAdded = "rules.redirect-added";

    /// <summary>A filter of another program runs after cowlook's rules.</summary>
    public const string PreviousFilterIncluded = "rules.previous-included";

    /// <summary>Somebody else may use a mail folder, a calendar or an address book, or may do something else there than before.</summary>
    public const string FolderShared = "folder.shared";
    public const string FolderUnshared = "folder.unshared";
    public const string CalendarShared = "calendar.shared";
    public const string CalendarUnshared = "calendar.unshared";
    public const string AddressBookShared = "address-book.shared";
    public const string AddressBookUnshared = "address-book.unshared";

    /// <summary>The cache of a mailbox was removed. The reason says why.</summary>
    public const string DataPurged = "data.purged";

    /// <summary>The operator ended all sessions of a person.</summary>
    public const string SessionsRevoked = "sessions.revoked";

    /// <summary>A backup was put back.</summary>
    public const string RestoreFinalized = "restore.finalized";

    /// <summary>The operator has asked for the protocol of a mailbox. The detail says which one.</summary>
    public const string TraceStarted = "trace.started";

    /// <summary>Everything cowlook had of a person was removed.</summary>
    public const string PrincipalRemoved = "principal.removed";

    public const string FilterReleased = "rules.released";

    /// <summary>An address mailcow has made up. The detail is the address.</summary>
    public const string TemporaryAddressAdded = "temporary-address.added";
    public const string TemporaryAddressDeleted = "temporary-address.deleted";

    /// <summary>What the mail server does with mail before it reaches a mailbox. The detail says what was changed.</summary>
    public const string ProtectionChanged = "protection.changed";

    /// <summary>Mail is fetched from somewhere else. The detail says from whom, or which number that had.</summary>
    public const string MailFetchAdded = "mail-fetch.added";
    public const string MailFetchDeleted = "mail-fetch.deleted";

    /// <summary>A message the spam filter had held back. The detail is its number at mailcow.</summary>
    public const string QuarantineReleased = "quarantine.released";
    public const string QuarantineDeleted = "quarantine.deleted";

    /// <summary>A key for signed or encrypted mail. The reason says whose, the detail which one.</summary>
    public const string KeyAdded = "key.added";
    public const string KeyRemoved = "key.removed";
    public const string KeyExported = "key.exported";
    public const string KeyPublished = "key.published";
    public const string KeyWithdrawn = "key.withdrawn";
}

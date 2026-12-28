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

    public const string FilterReleased = "rules.released";
}

namespace Cowlook.Contracts;

/// <summary>Why a sign-in was refused, or why there is no session any more.</summary>
public static class SignInReasons
{
    // A refused sign-in. It ends on the page /signed-out.
    public const string MailboxInactive = "mailbox-inactive";
    public const string PasswordChangeRequired = "password-change-required";
    public const string AccessDisabled = "access-disabled";
    public const string NoMailbox = "no-mailbox";
    public const string NotAllowed = "not-allowed";
    public const string StateInvalid = "state-invalid";
    public const string WrongCredentials = "wrong-credentials";
    public const string TemporarilyUnavailable = "temporarily-unavailable";
    public const string ConfigurationError = "configuration-error";

    // The end of a session.
    /// <summary>The browser has no session that the server knows.</summary>
    public const string None = "none";

    public const string SignedOut = "signed-out";
    public const string Idle = "idle";
    public const string Absolute = "absolute";
    public const string SessionLimit = "session-limit";

    /// <summary>mailcow took the access away: password changed, app password removed or switched off.</summary>
    public const string CredentialRejected = "credential-rejected";

    public const string MailboxUnavailable = "mailbox-unavailable";

    /// <summary>The operator ended all sessions.</summary>
    public const string Operator = "operator";
}

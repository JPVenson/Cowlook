namespace Cowlook.Core.Broker;

/// <summary>Why a grant is over.</summary>
public static class GrantEndReasons
{
    public const string MailboxUnavailable = "mailbox-unavailable";
    public const string PasswordChanged = "password-changed";
    public const string CredentialRemoved = "credential-removed";
    public const string CredentialDisabled = "credential-disabled";

    /// <summary>31 days have passed since the last sign-in.</summary>
    public const string Expired = "expired";

    /// <summary>The broker does not know the grant, for example because its list was lost.</summary>
    public const string Unknown = "unknown";
}

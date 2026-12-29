namespace Cowlook.Contracts;

/// <summary>
/// What the address of the application says after somebody has come back from a provider. A code of <see cref="ProblemCodes"/> is
/// possible too.
/// </summary>
public static class AccountLinkResults
{
    /// <summary>Where it stands in the address.</summary>
    public const string Parameter = "linked";

    public const string Done = "ok";

    /// <summary>It took too long, was used before, or belongs to another browser.</summary>
    public const string StateInvalid = "state-invalid";

    /// <summary>The person did not agree, or not to everything that is needed.</summary>
    public const string ConsentMissing = "consent-missing";

    /// <summary>The provider knows the person but does not let programs into the mailbox. At Outlook.com IMAP is off at first.</summary>
    public const string MailboxClosed = "mailbox-closed";

    /// <summary>The new consent is for another mailbox than the one that needed it.</summary>
    public const string OtherAccount = "other-account";
}

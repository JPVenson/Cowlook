namespace Cowlook.Core.Mail;

public enum SubmissionOutcome
{
    Accepted,

    /// <summary>Nobody has received anything, and trying again does not help.</summary>
    Refused,

    /// <summary>Nobody has received anything. A later attempt may work.</summary>
    Postponed,

    /// <summary>The server does not accept the app password.</summary>
    CredentialRefused,

    /// <summary>The connection broke after the message had begun. It may or may not have arrived.</summary>
    Unknown
}

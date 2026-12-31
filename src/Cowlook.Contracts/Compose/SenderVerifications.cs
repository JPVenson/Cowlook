namespace Cowlook.Contracts;

/// <summary>Whether a mailbox may send from an address somebody has added.</summary>
public static class SenderVerifications
{
    /// <summary>mailcow lists it, or the mail server has accepted it.</summary>
    public const string Confirmed = "confirmed";

    /// <summary>The mail server could not be asked, or gave no clear answer.</summary>
    public const string Unknown = "unknown";

    /// <summary>The mail server has refused it since it was added.</summary>
    public const string Denied = "denied";
}

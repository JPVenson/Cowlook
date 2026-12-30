namespace Cowlook.Contracts;

/// <summary>What the mail server does with mail for a mailbox before it gets there.</summary>
/// <param name="Strictness">A constant of <see cref="JunkStrictness"/>.</param>
/// <param name="JunkScore">A message with as many points goes to the junk folder.</param>
/// <param name="RefuseScore">A message with as many points is not taken at all.</param>
/// <param name="HeldBackMail">How often the server writes about what it holds back: <c>never</c>, <c>hourly</c>, <c>daily</c> or <c>weekly</c>.</param>
/// <param name="HeldBackKinds">About what: <c>refused</c>, <c>junk</c> or <c>all</c>.</param>
/// <param name="EncryptedArrival">Mail from servers that do not encrypt the way is refused.</param>
/// <param name="EncryptedSending">Mail to servers that do not encrypt the way comes back.</param>
public sealed record MailProtection(
    string Strictness,
    double JunkScore,
    double RefuseScore,
    IReadOnlyList<FilteredSender> Senders,
    string HeldBackMail,
    string HeldBackKinds,
    bool EncryptedArrival,
    bool EncryptedSending);

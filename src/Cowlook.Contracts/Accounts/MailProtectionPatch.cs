using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>What is null stays as it is. The members are those of <see cref="MailProtection"/>.</summary>
public sealed record MailProtectionPatch(
    [AllowedValues(JunkStrictness.Usual, JunkStrictness.Strict, JunkStrictness.Lenient, null)] string? Strictness = null,
    [AllowedValues("never", "hourly", "daily", "weekly", null)] string? HeldBackMail = null,
    [AllowedValues("refused", "junk", "all", null)] string? HeldBackKinds = null,
    bool? EncryptedArrival = null,
    bool? EncryptedSending = null,
    SenderListing? Sender = null);

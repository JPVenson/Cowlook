namespace Cowlook.Contracts;

/// <summary>What messages from an address have in common.</summary>
/// <param name="Address">An address, <c>*@domain</c> for all of a domain that have nothing of their own, or <c>*</c> for all others.</param>
/// <param name="Origin"><c>system</c> for the mailbox itself, <c>user</c>, <c>remembered</c> for a typed address that was used, or <c>listed</c> for one mailcow names.</param>
/// <param name="SignatureForNew">The id of a signature, <see cref="Signature.None"/>, or null for the one of the account (<see cref="AccountSignatures"/>).</param>
/// <param name="SignatureForReply">For replies and forwards, in the same way.</param>
/// <param name="SentFolder">Where copies go, or null for the usual folder.</param>
/// <param name="IsHidden">Not offered until somebody types it.</param>
/// <param name="Verification">What the mail server thinks of it, a constant of <see cref="SenderVerifications"/>. Null for what needs no answer: the mailbox itself, and what mailcow lists.</param>
public sealed record Identity(
    Guid? Id, Guid AccountId, string Address, string? DisplayName, string? ReplyTo, string Origin, bool IsDefault, Guid? SignatureForNew, Guid? SignatureForReply,
    Guid? SentFolder = null, bool IsHidden = false, string? Verification = null);

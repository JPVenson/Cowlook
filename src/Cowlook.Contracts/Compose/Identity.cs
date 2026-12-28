namespace Cowlook.Contracts;

/// <param name="Origin"><c>system</c> for the mailbox itself, <c>user</c>, <c>remembered</c> for a typed address that was used, or <c>listed</c> for one mailcow names.</param>
public sealed record Identity(
    Guid? Id, Guid AccountId, string Address, string? DisplayName, string? ReplyTo, string Origin, bool IsDefault, Guid? SignatureForNew, Guid? SignatureForReply);

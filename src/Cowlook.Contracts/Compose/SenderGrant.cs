namespace Cowlook.Contracts;

/// <summary>A permission to send that the mail server lists. There can be more: the server decides about every address.</summary>
/// <param name="Pattern">An address, <c>*@domain</c> or <c>*</c>.</param>
/// <param name="Source">One of <c>ownAddress</c>, <c>alias</c>, <c>sharedAlias</c>, <c>catchAll</c>, <c>aliasDomain</c>, <c>acl</c>.</param>
public sealed record SenderGrant(Guid AccountId, string Pattern, string Source);

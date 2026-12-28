namespace Cowlook.Core.Broker;

/// <param name="Pattern">An address, <c>*@domain</c>, or <c>*</c>.</param>
/// <param name="Source">One of <c>ownAddress</c>, <c>alias</c>, <c>sharedAlias</c>, <c>catchAll</c>, <c>aliasDomain</c>, <c>acl</c>.</param>
public sealed record ListedSender(string Pattern, string Source);

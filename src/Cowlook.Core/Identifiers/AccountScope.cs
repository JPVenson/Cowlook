namespace Cowlook.Core.Identifiers;

/// <summary>One account together with the principal that owns it.</summary>
public readonly record struct AccountScope(PrincipalId PrincipalId, AccountId AccountId);

namespace Cowlook.Core.Identifiers;

/// <summary>
/// The signed-in person. Every repository call that reads or writes owned data takes a scope, so an id
/// from a request can never be resolved outside the data of its owner.
/// </summary>
public readonly record struct PrincipalScope(PrincipalId PrincipalId);

namespace Cowlook.Contracts;

/// <summary>A sender the spam filter does not have to judge.</summary>
/// <param name="Pattern">An address, or <c>*@example.org</c> for everybody there.</param>
/// <param name="IsTrusted">Its mail always arrives. Otherwise the server refuses it.</param>
/// <param name="IsForDomain">The administrator has listed it for everybody, so it cannot be taken away here.</param>
public sealed record FilteredSender(string Pattern, bool IsTrusted, bool IsForDomain = false);

namespace Cowlook.Core.Rules;

/// <summary>From whom automatic replies are.</summary>
public sealed record ReplySender(string Address, string? Name = null);

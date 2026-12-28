namespace Cowlook.Contracts;

/// <param name="IsTemplate">A text to insert while writing, and no signature.</param>
public sealed record Signature(Guid Id, Guid AccountId, string Name, string Html, bool IsTemplate = false);

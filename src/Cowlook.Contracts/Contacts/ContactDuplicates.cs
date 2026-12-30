namespace Cowlook.Contracts;

/// <summary>Contacts that are probably the same person.</summary>
/// <param name="Contacts">The one with most in it comes first.</param>
public sealed record ContactDuplicates(IReadOnlyList<ContactSummary> Contacts);

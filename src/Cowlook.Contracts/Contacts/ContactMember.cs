namespace Cowlook.Contracts;

/// <summary>Somebody in a distribution list.</summary>
/// <param name="ContactId">The contact, if it is known here.</param>
public sealed record ContactMember(string? Name, string? Address, Guid? ContactId);

namespace Cowlook.Core.Contacts;

/// <summary>An entry of a distribution list.</summary>
/// <param name="Reference">The resource or the UID of the contact, if the list names one.</param>
public sealed record ContactMember(string? Address, string? Name, string? Reference);

namespace Cowlook.Core.Contacts;

/// <param name="Person">Address of a person or name of a group, or null for everybody without an entry of their own.</param>
/// <param name="Name">As the server knows them. Null if it is the same or unknown.</param>
public sealed record BookGrant(string? Person, bool IsGroup, string? Name, BookRights Rights);

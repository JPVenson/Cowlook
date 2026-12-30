namespace Cowlook.Contracts;

/// <summary>Contacts in a file of a message, to be looked at before somebody adds them. Their ids and address books are empty.</summary>
/// <param name="Items">The first 50.</param>
/// <param name="Total">How many the file has, with distribution lists.</param>
public sealed record AttachedContacts(IReadOnlyList<ContactDetail> Items, int Total);

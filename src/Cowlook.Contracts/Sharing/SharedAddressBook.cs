namespace Cowlook.Contracts;

/// <summary>An address book a colleague lets this person see.</summary>
/// <param name="Key">Only for adding it.</param>
/// <param name="IsAdded">It is among the address books of this person already.</param>
public sealed record SharedAddressBook(string Key, string Name, bool CanWrite, bool IsAdded);

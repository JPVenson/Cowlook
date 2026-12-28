namespace Cowlook.Contracts;

/// <param name="Name">Of the owner. Null if it is unknown.</param>
public sealed record SharedAddressBookList(string Owner, string? Name, IReadOnlyList<SharedAddressBook> Items);

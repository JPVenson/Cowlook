namespace Cowlook.Contracts;

/// <param name="Items">Everybody without an entry of their own is always the first.</param>
public sealed record AddressBookShareList(IReadOnlyList<AddressBookShare> Items);

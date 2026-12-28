namespace Cowlook.Contracts;

/// <param name="Person">Address of a person, name of a group, or <c>everybody</c>.</param>
/// <param name="Kind"><c>person</c>, <c>group</c> or <c>everybody</c> without an entry of their own.</param>
/// <param name="Name">Null if it is unknown or the same.</param>
public sealed record AddressBookShare(string Person, string Kind, string? Name, bool CanRead, bool CanEdit, bool CanCreate, bool CanDelete);

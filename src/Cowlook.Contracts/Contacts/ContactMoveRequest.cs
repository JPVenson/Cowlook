namespace Cowlook.Contracts;

/// <summary>Puts a contact into another address book, also one of another account. It gets a new id there.</summary>
/// <param name="NewId">The id, so that the caller knows it and can send the request once more.</param>
public sealed record ContactMoveRequest([NotEmptyId] Guid AddressBookId, [NewId] Guid NewId);

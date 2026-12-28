namespace Cowlook.Core.Contacts;

/// <param name="ChangeMarker">Opaque; differs when the content may have changed. Null if the server has none.</param>
/// <param name="CardVersion">The version new contacts have to be written in.</param>
public sealed record RemoteAddressBook(
    string Key, string Name, AddressBookKind Kind, bool IsWritable, string? ChangeMarker, ContactCardVersion CardVersion);

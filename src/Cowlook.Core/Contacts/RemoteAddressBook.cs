namespace Cowlook.Core.Contacts;

/// <param name="ChangeMarker">Opaque; differs when the content may have changed. Null if the server has none.</param>
/// <param name="IsDefault">The server itself puts new contacts there. No server but SOGo has such an address book.</param>
/// <param name="OwnerAddress">Of a colleague, as far as the server tells.</param>
/// <param name="CardVersion">The version new contacts have to be written in.</param>
public sealed record RemoteAddressBook(
    string Key, string Name, AddressBookKind Kind, bool IsWritable, string? ChangeMarker, ContactCardVersion CardVersion, bool IsDefault = false,
    string? OwnerAddress = null, AddressBookCapabilities Capabilities = AddressBookCapabilities.None);

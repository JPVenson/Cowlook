using Cowlook.Core.Contacts;

namespace Cowlook.Core.Repositories;

/// <param name="OwnerAddress">Of a colleague, as far as the server tells.</param>
/// <param name="IsDefault">New contacts belong here. At most one address book of an account has it, whatever others are called.</param>
public sealed record ListedAddressBookDto(string RemoteKey, string Name, AddressBookKind Kind, bool IsWritable, ContactCardVersion CardVersion, bool IsDefault,
    string? OwnerAddress, AddressBookCapabilities Capabilities);

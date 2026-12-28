using Cowlook.Core.Contacts;

namespace Cowlook.Core.Repositories;

public sealed record ListedAddressBookDto(string RemoteKey, string Name, AddressBookKind Kind, bool IsWritable, ContactCardVersion CardVersion);

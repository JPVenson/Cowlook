using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;

namespace Cowlook.Core.Repositories;

/// <param name="Checkpoint">Null until the address book was read completely.</param>
public sealed record AddressBookDto(
    AddressBookId Id, AccountId AccountId, ListedAddressBookDto Listed, int ContactCount, SyncCheckpoint? Checkpoint, DateTimeOffset? ComparedAt);

using Cowlook.Core.Contacts;

namespace Cowlook.Persistence.Entities;

/// <summary>cache.address_book.</summary>
internal sealed class AddressBookEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; set; }
    public AddressBookKind Kind { get; set; }
    public bool IsWritable { get; set; }
    public ContactCardVersion CardVersion { get; set; }
    public string? OwnerAddress { get; set; }
    public AddressBookCapabilities Capabilities { get; set; }

    /// <summary>Null until everything was read once.</summary>
    public string? Checkpoint { get; set; }
    public DateTimeOffset? ComparedAt { get; set; }
    public AccountEntity? Account { get; init; }
    public ContainerEntity? Container { get; init; }
}

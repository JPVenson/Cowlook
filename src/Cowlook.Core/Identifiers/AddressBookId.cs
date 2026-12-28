namespace Cowlook.Core.Identifiers;

public readonly record struct AddressBookId(Guid Value)
{
    public static AddressBookId New() => new(Guid.CreateVersion7());
}

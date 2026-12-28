namespace Cowlook.Core.Contacts;

/// <summary>What the person can do with an address book itself. It is stored, so the numbers stay.</summary>
[Flags]
public enum AddressBookCapabilities
{
    None = 0,
    Rename = 1 << 0,
    Delete = 1 << 1,

    /// <summary>Let colleagues use it.</summary>
    Share = 1 << 2,

    /// <summary>It belongs to a colleague and can be taken out of the list.</summary>
    Leave = 1 << 3
}

namespace Cowlook.Core.Contacts;

public enum AddressBookKind
{
    Personal,
    Shared,

    /// <summary>Filled by the server with people the user wrote to.</summary>
    Collected,

    /// <summary>The people of the organisation. Always read-only.</summary>
    Directory
}

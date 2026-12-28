namespace Cowlook.Core.Contacts;

/// <summary>A contact or a distribution list of a file.</summary>
/// <param name="Uid">Of the file, or made from the content, so that the same file finds what it has brought before.</param>
/// <param name="Name">Made from the UID, for the resource at the server.</param>
/// <param name="Raw">The card of a contact. Of a list it is not used.</param>
/// <param name="List">A distribution list. Its members are named by the UID of the file, or by an address.</param>
public sealed record ContactFileItem(string Uid, string Name, string Raw, ContactListDraft? List = null);

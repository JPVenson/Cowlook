namespace Cowlook.Core.Contacts;

/// <summary>What somebody may do with the contacts of an address book. Without any right it does not exist for them.</summary>
public sealed record BookRights(bool CanRead, bool CanEdit, bool CanCreate, bool CanDelete);

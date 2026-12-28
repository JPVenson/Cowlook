namespace Cowlook.Contracts;

/// <param name="Kind">
/// <c>personal</c>, <c>shared</c>, <c>collected</c> (filled by the server with people the person wrote to) or <c>directory</c> (the
/// people of the organisation, always read-only).
/// </param>
/// <param name="IsDefault">New contacts belong here.</param>
/// <param name="CanShare">Colleagues can be let in.</param>
/// <param name="CanLeave">It belongs to a colleague. Deleting it only takes it out of the list.</param>
/// <param name="Owner">Address of the colleague.</param>
/// <param name="IsLoaded">False while its content is read for the first time.</param>
public sealed record AddressBookSummary(
    Guid Id, Guid AccountId, string Name, string Kind, bool CanWrite, bool IsDefault, int ContactCount, bool IsLoaded,
    bool CanRename = false, bool CanDelete = false, bool CanShare = false, bool CanLeave = false, string? Owner = null);

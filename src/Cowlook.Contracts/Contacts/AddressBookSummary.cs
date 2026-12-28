namespace Cowlook.Contracts;

/// <param name="Kind">
/// <c>personal</c>, <c>shared</c>, <c>collected</c> (filled by the server with people the person wrote to) or <c>directory</c> (the
/// people of the organisation, always read-only).
/// </param>
/// <param name="IsDefault">New contacts belong here.</param>
/// <param name="IsLoaded">False while its content is read for the first time.</param>
public sealed record AddressBookSummary(
    Guid Id, Guid AccountId, string Name, string Kind, bool CanWrite, bool IsDefault, int ContactCount, bool IsLoaded);

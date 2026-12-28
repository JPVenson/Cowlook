namespace Cowlook.Contracts;

/// <param name="Kind"><c>person</c>, <c>organization</c> or <c>list</c>.</param>
/// <param name="SortName">Family name first.</param>
/// <param name="Email">The preferred address.</param>
/// <param name="Phone">The preferred number.</param>
/// <param name="MemberCount">Only for a list.</param>
/// <param name="HasPhoto">There is a picture at <c>contacts/{contactId}/photo</c>.</param>
public sealed record ContactSummary(
    Guid ContactId,
    Guid AddressBookId,
    Guid AccountId,
    string Kind,
    string DisplayName,
    string SortName,
    string? Email,
    string? Phone,
    string? Company,
    string? JobTitle,
    int? MemberCount,
    bool HasPhoto,
    bool CanEdit,
    string Etag);

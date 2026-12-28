using Cowlook.Core.Contacts;

namespace Cowlook.Core.Repositories;

/// <summary>What lists and suggestions show of a contact, taken from the text of its card.</summary>
/// <param name="SortName">Family name first.</param>
/// <param name="Emails">The preferred one first.</param>
/// <param name="MemberCount">For a list.</param>
/// <param name="SearchText">Everything somebody may look for, folded.</param>
public sealed record ContactSummaryDto(
    ContactKind Kind,
    string DisplayName,
    string SortName,
    IReadOnlyList<string> Emails,
    string? Phone,
    string? Company,
    string? JobTitle,
    int MemberCount,
    bool HasPhoto,
    string SearchText);

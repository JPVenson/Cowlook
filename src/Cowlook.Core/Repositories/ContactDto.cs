using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="Raw">The text as the server delivered it. Null in lists.</param>
public sealed record ContactDto(
    ContactId Id,
    AccountId AccountId,
    AddressBookId AddressBookId,
    string RemoteKey,
    string? RemoteVersion,
    string? Raw,
    ContactSummaryDto Summary,
    long Change);

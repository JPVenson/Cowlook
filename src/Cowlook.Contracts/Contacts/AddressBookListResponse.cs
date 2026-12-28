namespace Cowlook.Contracts;

/// <param name="Items">In display order.</param>
public sealed record AddressBookListResponse(IReadOnlyList<AddressBookSummary> Items);

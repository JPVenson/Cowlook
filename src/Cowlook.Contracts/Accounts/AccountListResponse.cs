namespace Cowlook.Contracts;

public sealed record AccountListResponse(IReadOnlyList<AccountSummary> Items);

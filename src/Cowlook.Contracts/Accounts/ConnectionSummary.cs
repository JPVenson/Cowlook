namespace Cowlook.Contracts;

public sealed record ConnectionSummary(
    string State = "active",
    string? Reason = null,
    string? Action = null,
    DateTimeOffset? Since = null);

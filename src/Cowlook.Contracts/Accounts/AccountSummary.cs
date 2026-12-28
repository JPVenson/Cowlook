namespace Cowlook.Contracts;

public sealed record AccountSummary(
    Guid Id,
    string BackendId,
    string BackendType,
    string Address,
    string? DisplayName,
    bool IsPrimary,
    string Origin,
    CapabilitySet Capabilities,
    ConnectionSummary Connection,
    SyncSummary Sync,
    AccountLinks Links);

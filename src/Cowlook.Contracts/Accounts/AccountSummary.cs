namespace Cowlook.Contracts;

/// <param name="Origin"><c>signIn</c>, or <c>linked</c> for an account the person has added.</param>
/// <param name="ServerName">What the operator calls the mail server.</param>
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
    AccountLinks Links,
    string? ServerName = null);

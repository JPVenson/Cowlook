namespace Cowlook.Core.Broker;

/// <param name="IsInOrder">Null if mailcow could not be asked.</param>
/// <param name="EndReason">Set if the grant is over.</param>
public sealed record GrantCheck(bool? IsInOrder, string? EndReason);

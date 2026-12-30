namespace Cowlook.Core.Broker;

/// <summary>How long a temporary address lives.</summary>
/// <param name="Days">From now on, 1 to 3650. Null for as long as somebody wants.</param>
/// <param name="Description">What it is for. Only for a new one.</param>
public sealed record TemporaryAddressTerm(int? Days, string? Description = null);

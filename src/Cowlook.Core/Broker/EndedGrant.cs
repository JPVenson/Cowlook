namespace Cowlook.Core.Broker;

/// <param name="Reason">A constant of <see cref="GrantEndReasons"/>.</param>
public sealed record EndedGrant(string GrantId, string Reason);

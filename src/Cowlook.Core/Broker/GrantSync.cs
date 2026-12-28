namespace Cowlook.Core.Broker;

/// <param name="Ended">Held grants that are over.</param>
/// <param name="Mailcow">One of <c>ok</c>, <c>unreachable</c>, <c>keyRefused</c>, <c>clientRefused</c>.</param>
public sealed record GrantSync(IReadOnlyList<EndedGrant> Ended, string Mailcow);

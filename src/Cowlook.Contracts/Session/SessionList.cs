namespace Cowlook.Contracts;

/// <param name="Items">The session that asks first, then those used last.</param>
public sealed record SessionList(IReadOnlyList<SessionEntry> Items);

namespace Cowlook.Contracts;

public sealed record OutboxList(IReadOnlyList<OutboxItem> Items);
